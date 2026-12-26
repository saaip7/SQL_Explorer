using Microsoft.SqlServer.TransactSql.ScriptDom;
using SQLExplorer.Parser;

namespace SQLExplorer.Analysis;

internal sealed class StatementInspection(SourceLocations locations)
{
    private readonly List<ClauseDetail> clauses = [];
    private readonly List<FieldMapping> mappings = [];

    public IReadOnlyList<ClauseDetail> Clauses => clauses.AsReadOnly();
    public IReadOnlyList<FieldMapping> Mappings => mappings.AsReadOnly();

    public void InspectCondition(BooleanExpression predicate, int statementId, string label)
    {
        clauses.Add(new(statementId, label, locations.GetSpan(predicate)));
        predicate.Accept(new ClauseVisitor(locations, clauses, statementId));
    }

    public void Inspect(TSqlStatement statement, int statementId, IEnumerable<RelationAccess> accesses)
    {
        statement.Accept(new ClauseVisitor(locations, clauses, statementId));
        var reads = accesses.Where(access => access.Kind == AccessKind.Read && access.Span.HasValue)
            .ToLookup(access => access.Span!.Value.Start.Offset);

        switch (statement)
        {
            case SelectStatement select:
                InspectQuery(select.QueryExpression, null, statementId, reads);
                break;
            case InsertStatement insert:
                var spec = insert.InsertSpecification;
                var targets = spec.Columns.Select(column => column.MultiPartIdentifier.Identifiers.Last().Value).ToArray();
                switch (spec.InsertSource)
                {
                    case SelectInsertSource source:
                        InspectQuery(source.Select, targets, statementId, reads);
                        break;
                    case ValuesInsertSource values:
                        for (int row = 0; row < values.RowValues.Count; row++)
                        {
                            var expressions = values.RowValues[row].ColumnValues;
                            AddMappings(expressions, targets, statementId, row + 1);
                        }
                        break;
                }
                break;
        }
    }

    private void InspectQuery(QueryExpression query, string[]? targets, int statementId,
        ILookup<int, RelationAccess> reads)
    {
        var branches = QuerySpecifications(query).ToArray();
        bool canMapTargets = targets is { Length: > 0 } && branches.All(branch =>
            branch.SelectElements.Count == targets.Length && branch.SelectElements.All(item => item is SelectScalarExpression));

        for (int index = 0; index < branches.Length; index++)
        {
            var branch = branches[index];
            var bindings = (branch.FromClause?.TableReferences ?? []).SelectMany(DirectSources)
                .ToLookup(item => item.Name, item => item.Table, StringComparer.OrdinalIgnoreCase);

            for (int column = 0; column < branch.SelectElements.Count; column++)
            {
                var item = branch.SelectElements[column];
                if (item is SelectScalarExpression scalar)
                {
                    var fields = new FieldVisitor(locations, bindings, reads);
                    scalar.Expression.Accept(fields);
                    string? target = targets is null
                        ? scalar.ColumnName?.Value ?? (scalar.Expression as ColumnReferenceExpression)?.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value
                        : canMapTargets ? targets[column] : null;
                    mappings.Add(new(statementId, index + 1, column + 1, target,
                        locations.GetSpan(scalar.Expression), fields.References.AsReadOnly()));
                }
                else
                {
                    mappings.Add(new(statementId, index + 1, column + 1, null, locations.GetSpan(item),
                        [new(locations.GetSpan(item), null)]));
                }
            }
        }
    }

    private void AddMappings(IList<ScalarExpression> expressions, string[] targets, int statementId, int branch)
    {
        for (int column = 0; column < expressions.Count; column++)
        {
            var fields = new FieldVisitor(locations, null, null);
            expressions[column].Accept(fields);
            mappings.Add(new(statementId, branch, column + 1,
                targets.Length == expressions.Count ? targets[column] : null,
                locations.GetSpan(expressions[column]), fields.References.AsReadOnly()));
        }
    }

    private static IEnumerable<QuerySpecification> QuerySpecifications(QueryExpression query) => query switch
    {
        QuerySpecification specification => [specification],
        QueryParenthesisExpression parenthesis => QuerySpecifications(parenthesis.QueryExpression),
        BinaryQueryExpression binary => QuerySpecifications(binary.FirstQueryExpression)
            .Concat(QuerySpecifications(binary.SecondQueryExpression)),
        _ => []
    };

    private static IEnumerable<(string Name, NamedTableReference? Table)> DirectSources(TableReference table) => table switch
    {
        JoinTableReference join => DirectSources(join.FirstTableReference).Concat(DirectSources(join.SecondTableReference)),
        JoinParenthesisTableReference parenthesis => DirectSources(parenthesis.Join),
        NamedTableReference named => [(named.Alias?.Value ?? named.SchemaObject.BaseIdentifier.Value, named)],
        TableReferenceWithAlias { Alias: { } alias } => [(alias.Value, null)],
        _ => []
    };

    private sealed class FieldVisitor(SourceLocations locations,
        ILookup<string, NamedTableReference?>? bindings, ILookup<int, RelationAccess>? reads) : TSqlFragmentVisitor
    {
        public List<FieldReference> References { get; } = [];

        public override void Visit(ColumnReferenceExpression node)
        {
            int? accessId = null;
            var parts = node.MultiPartIdentifier?.Identifiers;
            if (parts?.Count == 2 && bindings is not null && reads is not null)
            {
                var candidates = bindings[parts[0].Value].ToArray();
                if (candidates is [NamedTableReference table] && reads[table.StartOffset].ToArray() is [var access])
                {
                    accessId = access.Id;
                }
            }

            References.Add(new(locations.GetSpan(node), accessId));
        }

        // A subquery has its own aliases and may also contain correlated references.
        public override void ExplicitVisit(ScalarSubquery node) => References.Add(new(locations.GetSpan(node), null));
    }

    private sealed class ClauseVisitor(SourceLocations locations, List<ClauseDetail> clauses,
        int statementId) : TSqlFragmentVisitor
    {
        private static readonly HashSet<string> Aggregates = new(StringComparer.OrdinalIgnoreCase)
        {
            "AVG", "COUNT", "COUNT_BIG", "MAX", "MIN", "SUM", "STRING_AGG", "STDEV", "STDEVP", "VAR", "VARP"
        };

        private void Add(string label, TSqlFragment fragment, TSqlFragment? condition = null) =>
            clauses.Add(new(statementId, label, locations.GetSpan(fragment),
                condition is null ? null : locations.GetSpan(condition)));

        public override void Visit(QualifiedJoin node) => Add(node.QualifiedJoinType switch
        {
            QualifiedJoinType.LeftOuter => "LEFT JOIN",
            QualifiedJoinType.RightOuter => "RIGHT JOIN",
            QualifiedJoinType.FullOuter => "FULL JOIN",
            _ => "INNER JOIN"
        }, node.SecondTableReference, node.SearchCondition);

        public override void Visit(UnqualifiedJoin node) => Add(node.UnqualifiedJoinType switch
        {
            UnqualifiedJoinType.CrossApply => "CROSS APPLY",
            UnqualifiedJoinType.OuterApply => "OUTER APPLY",
            _ => "CROSS JOIN"
        }, node.SecondTableReference);

        public override void Visit(WhereClause node) => Add("WHERE", node, node.SearchCondition);
        public override void Visit(HavingClause node) => Add("HAVING", node, node.SearchCondition);
        public override void Visit(GroupByClause node) => Add("GROUP BY", node);
        public override void Visit(CommonTableExpression node) => Add("CTE", node);
        public override void Visit(CaseExpression node) => Add("CASE", node);
        public override void Visit(OverClause node) => Add("WINDOW", node);

        public override void Visit(FunctionCall node)
        {
            if (node.CallTarget is null && Aggregates.Contains(node.FunctionName.Value))
            {
                Add("AGGREGATE", node);
            }
        }
    }
}
