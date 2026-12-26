using Microsoft.SqlServer.TransactSql.ScriptDom;
using SQLExplorer.Parser;

namespace SQLExplorer.Analysis;

internal sealed class TableAccessAnalysis(SourceLocations locations)
{
    private readonly List<Relation> relations = [];
    private readonly List<RelationAccess> accesses = [];
    private readonly List<DataDependency> dependencies = [];
    private readonly List<AnalysisDiagnostic> diagnostics = [];
    private readonly Dictionary<RelationKey, Relation> namedTables = [];
    private readonly Dictionary<int, int> cteDefinitions = [];

    public IReadOnlyList<Relation> Relations => relations.AsReadOnly();
    public IReadOnlyList<RelationAccess> Accesses => accesses.AsReadOnly();
    public IReadOnlyList<DataDependency> Dependencies => dependencies.AsReadOnly();
    public IReadOnlyList<AnalysisDiagnostic> Diagnostics => diagnostics.AsReadOnly();

    public void AnalyzeStatement(TSqlStatement statement, StatementContext context)
    {
        switch (statement)
        {
            case SelectStatement select:
                var ctes = AnalyzeCtes(select.WithCtesAndXmlNamespaces, context);
                var inputs = CollectReads(select, context, ctes);
                if (select.Into is not null)
                {
                    Write(GetTable(select.Into, context), select.Into, inputs, context, createsTable: true);
                }
                break;
            case InsertStatement insert:
                AnalyzeInsert(insert, context);
                break;
            case ExecuteStatement execute:
                Report(AnalysisDiagnosticKind.OpaqueExecution,
                    "The executed SQL or procedure body is unresolved.", execute, context);
                context.Scope.Flow.MarkUnknownChanges();
                break;
            case CreateTableStatement create when IsTemporary(create.SchemaObjectName)
                && create.SelectStatement is null && create.CloneSource is null:
                context.Scope.Flow.DeclareEmpty(GetTable(create.SchemaObjectName, context).Id);
                break;
            case TruncateTableStatement truncate when IsTemporary(truncate.TableName)
                && truncate.PartitionRanges.Count == 0:
                context.Scope.Flow.DeclareEmpty(GetTable(truncate.TableName, context).Id);
                break;
            case DropTableStatement drop:
                foreach (var name in drop.Objects)
                {
                    if (IsTemporary(name))
                    {
                        if (namedTables.TryGetValue(GetTableKey(name, context), out var relation))
                        {
                            context.Scope.Flow.Forget(relation.Id);
                        }
                    }
                    else
                    {
                        Report(AnalysisDiagnosticKind.UnsupportedSyntax, "Permanent table DDL is outside table access coverage.", name, context);
                    }
                }
                break;
            case UseStatement:
                context.Scope.Flow.TableScope = context.Id;
                break;
            case RollbackTransactionStatement:
                context.Scope.Flow.ForgetAll();
                break;
            case BeginTransactionStatement or CommitTransactionStatement or SaveTransactionStatement
                or PredicateSetStatement or ThrowStatement:
                break;
            case DeclareVariableStatement or SetVariableStatement or PrintStatement
                or ReturnStatement or RaiseErrorStatement:
                ReadExpressions(statement, context);
                break;
            default:
                Report(AnalysisDiagnosticKind.UnsupportedSyntax,
                    $"Table access analysis is unavailable for {statement.GetType().Name}.", statement, context);
                context.Scope.Flow.MarkUnknownChanges();
                break;
        }
    }

    public void ReadExpressions(TSqlFragment fragment, StatementContext context) => CollectReads(fragment, context);

    public void Report(AnalysisDiagnosticKind kind, string message, TSqlFragment fragment, StatementContext context) =>
        diagnostics.Add(new(kind, context.Id, message, locations.GetSpan(fragment)));

    private void AnalyzeInsert(InsertStatement insert, StatementContext context)
    {
        var specification = insert.InsertSpecification;
        var ctes = AnalyzeCtes(insert.WithCtesAndXmlNamespaces, context);
        var inputs = CollectReads(specification.InsertSource, context, ctes);
        inputs.AddRange(CollectReads(specification.TopRowFilter, context, ctes));
        CollectReads(specification.OutputClause, context, ctes);

        var output = specification.OutputIntoClause;
        var outputInputs = new List<int>();
        if (output is not null)
        {
            foreach (var expression in output.SelectColumns)
            {
                outputInputs.AddRange(CollectReads(expression, context, ctes));
            }
        }

        WriteTarget(specification.Target, inputs, context, ctes);
        if (output is not null)
        {
            WriteTarget(output.IntoTable, inputs.Concat(outputInputs), context, ctes);
        }
    }

    private void WriteTarget(TableReference target, IEnumerable<int> inputs, StatementContext context,
        IReadOnlyDictionary<string, Relation> ctes)
    {
        if (target is NamedTableReference named && FindCte(named.SchemaObject, ctes) is null)
        {
            Write(GetTable(named.SchemaObject, context), named.SchemaObject, inputs, context, createsTable: false);
        }
        else
        {
            Report(AnalysisDiagnosticKind.UnresolvedBinding,
                "The write target is outside direct named-table coverage.", target, context);
            context.Scope.Flow.MarkUnknownChanges();
        }
    }

    private Dictionary<string, Relation> AnalyzeCtes(WithCtesAndXmlNamespaces? with, StatementContext context,
        IReadOnlyDictionary<string, Relation>? inherited = null)
    {
        var visible = inherited is null
            ? new Dictionary<string, Relation>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, Relation>(inherited, StringComparer.OrdinalIgnoreCase);
        if (with is null)
        {
            return visible;
        }

        foreach (var cte in with.CommonTableExpressions)
        {
            var relation = AddRelation(cte.ExpressionName, cte.ExpressionName.Value, RelationKind.Cte, context.Id);
            int definition = AddAccess(relation, cte.ExpressionName, AccessKind.Write, context);
            cteDefinitions.Add(relation.Id, definition);
            visible[cte.ExpressionName.Value] = relation;

            var inner = cte.WithCtesAndXmlNamespaces is null
                ? visible
                : AnalyzeCtes(cte.WithCtesAndXmlNamespaces, context, visible);
            ConnectInputs(CollectReads(cte.QueryExpression, context, inner, relation.Id), definition);
        }

        return visible;
    }

    private List<int> CollectReads(TSqlFragment? fragment, StatementContext context,
        IReadOnlyDictionary<string, Relation>? ctes = null, int? currentCte = null)
    {
        var collector = new ReadCollector(this, context, ctes, currentCte);
        fragment?.Accept(collector);
        return collector.Inputs;
    }

    private int Read(NamedTableReference reference, StatementContext context,
        IReadOnlyDictionary<string, Relation>? ctes, int? currentCte)
    {
        var relation = FindCte(reference.SchemaObject, ctes) ?? GetTable(reference.SchemaObject, context);
        int access = AddAccess(relation, reference, AccessKind.Read, context, reference.Alias?.Value);
        if (relation.Kind == RelationKind.Cte)
        {
            dependencies.Add(new(cteDefinitions[relation.Id], access, relation.Id == currentCte
                ? DependencyKind.RecursiveReference : DependencyKind.CteDefinition));
        }
        else if (relation.Kind == RelationKind.TemporaryTable)
        {
            var producers = context.Scope.Flow.GetProducers(relation.Id);
            foreach (int producer in producers.AccessIds)
            {
                dependencies.Add(new(producer, access, DependencyKind.PossibleProducer));
            }

            if (producers.MayBeExternal)
            {
                Report(AnalysisDiagnosticKind.UnresolvedBinding,
                    "A temporary-table producer is unresolved on at least one path.", reference, context);
            }
        }

        return access;
    }

    private void Write(Relation relation, TSqlFragment target, IEnumerable<int> inputs,
        StatementContext context, bool createsTable)
    {
        int access = AddAccess(relation, target, AccessKind.Write, context);
        ConnectInputs(inputs, access);
        if (relation.Kind == RelationKind.TemporaryTable)
        {
            context.Scope.Flow.RecordWrite(relation.Id, access, createsTable);
        }
    }

    private void ConnectInputs(IEnumerable<int> inputs, int write)
    {
        foreach (int input in inputs)
        {
            dependencies.Add(new(input, write, DependencyKind.InputToOutput));
        }
    }

    private int AddAccess(Relation relation, TSqlFragment reference, AccessKind kind,
        StatementContext context, string? alias = null)
    {
        int id = accesses.Count + 1;
        accesses.Add(new(id, context.Id, relation.Id, kind, locations.GetSpan(reference), alias));
        return id;
    }

    private Relation GetTable(SchemaObjectName name, StatementContext context)
    {
        var key = GetTableKey(name, context);
        if (!namedTables.TryGetValue(key, out var relation))
        {
            relation = AddRelation(name, name.BaseIdentifier.Value, key.Kind, key.ScopeId);
            namedTables.Add(key, relation);
        }

        return relation;
    }

    private Relation AddRelation(TSqlFragment declaration, string fallback, RelationKind kind, int scopeId)
    {
        var span = locations.GetSpan(declaration);
        var relation = new Relation(relations.Count + 1,
            span is { } range ? locations.GetText(range) : fallback, kind, scopeId);
        relations.Add(relation);
        return relation;
    }

    private static Relation? FindCte(SchemaObjectName name, IReadOnlyDictionary<string, Relation>? ctes) =>
        name.Identifiers.Count == 1 ? ctes?.GetValueOrDefault(name.BaseIdentifier.Value) : null;

    private static bool IsTemporary(SchemaObjectName name) =>
        name.ServerIdentifier is null && name.BaseIdentifier.Value.StartsWith('#');

    private static RelationKey GetTableKey(SchemaObjectName name, StatementContext context)
    {
        if (IsTemporary(name))
        {
            return new(RelationKind.TemporaryTable, context.Scope.Id, null, null, null, Fold(name.BaseIdentifier)!);
        }

        return new(RelationKind.Table, context.Scope.Flow.TableScope ?? context.Id,
            Fold(name.ServerIdentifier), Fold(name.DatabaseIdentifier), Fold(name.SchemaIdentifier), Fold(name.BaseIdentifier)!);
    }

    private static string? Fold(Identifier? identifier) => identifier?.Value.ToUpperInvariant();

    private readonly record struct RelationKey(RelationKind Kind, int ScopeId,
        string? Server, string? Database, string? Schema, string Object);

    private sealed class ReadCollector(TableAccessAnalysis owner, StatementContext context,
        IReadOnlyDictionary<string, Relation>? ctes, int? currentCte) : TSqlFragmentVisitor
    {
        public List<int> Inputs { get; } = [];

        // CTE bodies have their own output event and scope.
        public override void ExplicitVisit(CommonTableExpression node) { }

        public override void Visit(NamedTableReference node)
        {
            var name = node.SchemaObject;
            if (context.Scope.IsTrigger && name.Identifiers.Count == 1
                && FindCte(name, ctes) is null
                && (name.BaseIdentifier.Value.Equals("inserted", StringComparison.OrdinalIgnoreCase)
                    || name.BaseIdentifier.Value.Equals("deleted", StringComparison.OrdinalIgnoreCase)))
            {
                owner.Report(AnalysisDiagnosticKind.UnresolvedBinding,
                    "The trigger transition table is outside named-table coverage.", node, context);
                return;
            }

            Inputs.Add(owner.Read(node, context, ctes, currentCte));
        }

        public override void Visit(TableReference node)
        {
            if (node is not (NamedTableReference or JoinTableReference or JoinParenthesisTableReference
                or OdbcQualifiedJoinTableReference or QueryDerivedTable or InlineDerivedTable
                or PivotedTableReference or UnpivotedTableReference))
            {
                owner.Report(AnalysisDiagnosticKind.UnsupportedSyntax,
                    $"Table source {node.GetType().Name} is outside named-table coverage.", node, context);
            }
        }

        public override void ExplicitVisit(DataModificationTableReference node)
        {
            owner.Report(AnalysisDiagnosticKind.UnsupportedSyntax,
                "Nested data modification is outside table access coverage.", node, context);
            context.Scope.Flow.MarkUnknownChanges();
        }

        public override void ExplicitVisit(ExecuteInsertSource node)
        {
            owner.Report(AnalysisDiagnosticKind.OpaqueExecution,
                "The source rows of INSERT EXEC are unresolved.", node, context);
            context.Scope.Flow.MarkUnknownChanges();
        }
    }
}
