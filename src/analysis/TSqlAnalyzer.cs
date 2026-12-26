using Microsoft.SqlServer.TransactSql.ScriptDom;
using SQLExplorer.Parser;

namespace SQLExplorer.Analysis;

public static class TSqlAnalyzer
{
    public static AnalysisResult Analyze(ParseResult parse)
    {
        ArgumentNullException.ThrowIfNull(parse);

        if (!parse.Succeeded || parse.Script is null)
        {
            return new AnalysisResult(parse, [], [], [], [], [], [], []);
        }

        return new StatementAnalysis(parse.Source).Analyze(parse);
    }

    private sealed class StatementAnalysis
    {
        private readonly SourceLocations locations;
        private readonly TableAccessAnalysis tables;
        private readonly StatementInspection inspection;
        private int nextStatementId;

        public StatementAnalysis(string source)
        {
            locations = new SourceLocations(source);
            tables = new TableAccessAnalysis(locations);
            inspection = new StatementInspection(locations);
        }

        public AnalysisResult Analyze(ParseResult parse)
        {
            var flow = new TemporaryTableFlow(tableScope: 0);
            var batches = parse.Script!.Batches.Select((batch, index) =>
                new StatementBatch(index + 1, AnalyzeList(batch.Statements, new(0, false, flow)))).ToArray();
            return new AnalysisResult(parse, batches, tables.Relations, tables.Accesses,
                tables.Dependencies, tables.Diagnostics, inspection.Clauses, inspection.Mappings);
        }

        private StatementNode[] AnalyzeList(IEnumerable<TSqlStatement> statements, ExecutionScope scope) =>
            statements.Select(statement => AnalyzeStatement(statement, scope)).ToArray();

        private StatementNode AnalyzeStatement(TSqlStatement statement, ExecutionScope scope)
        {
            int id = ++nextStatementId;
            var context = new StatementContext(id, scope);
            var blocks = AnalyzeBlocks(statement, context);
            return new StatementNode(id, statement.GetType().Name, locations.GetSpan(statement), blocks);
        }

        private StatementBlock[] AnalyzeBlocks(TSqlStatement statement, StatementContext context)
        {
            var scope = context.Scope;
            switch (statement)
            {
                case ProcedureStatementBodyBase module when module.StatementList is not null:
                    return [Body(module.StatementList, new(context.Id, false, new(context.Id)))];
                case TriggerStatementBody trigger when trigger.StatementList is not null:
                    return [Body(trigger.StatementList, new(context.Id, true, new(context.Id)))];
                case BeginEndBlockStatement beginEnd:
                    return [Body(beginEnd.StatementList, scope)];
                case IfStatement conditional:
                    tables.ReadExpressions(conditional.Predicate, context);
                    inspection.InspectCondition(conditional.Predicate, context.Id, "IF");
                    var thenScope = scope.Copy();
                    var elseScope = scope.Copy();
                    var thenBlock = new StatementBlock(StatementBlockKind.Then,
                        [AnalyzeStatement(conditional.ThenStatement, thenScope)]);
                    var elseStatements = conditional.ElseStatement is null
                        ? Array.Empty<StatementNode>()
                        : [AnalyzeStatement(conditional.ElseStatement, elseScope)];
                    scope.Flow.Merge(thenScope.Flow, elseScope.Flow);
                    return conditional.ElseStatement is null
                        ? [thenBlock]
                        : [thenBlock, new(StatementBlockKind.Else, elseStatements)];
                case TryCatchStatement tryCatch:
                    var tryScope = scope.Copy();
                    var tryStatements = AnalyzeList(tryCatch.TryStatements.Statements, tryScope);
                    // The CATCH may be entered after any part of the TRY has run.
                    int? catchTableScope = tryScope.Flow.TableScope == scope.Flow.TableScope
                        ? scope.Flow.TableScope : null;
                    var catchScope = scope with { Flow = new TemporaryTableFlow(catchTableScope) };
                    var catchStatements = AnalyzeList(tryCatch.CatchStatements.Statements, catchScope);
                    scope.Flow.Merge(tryScope.Flow, catchScope.Flow);
                    return [new(StatementBlockKind.Try, tryStatements), new(StatementBlockKind.Catch, catchStatements)];
                case WhileStatement loop:
                    tables.ReadExpressions(loop.Predicate, context);
                    inspection.InspectCondition(loop.Predicate, context.Id, "WHILE");
                    tables.Report(AnalysisDiagnosticKind.LimitedControlFlow,
                        "Temporary-table producers from earlier loop iterations are unresolved.", loop, context);
                    var entryScope = scope.Copy();
                    var bodyScope = scope.Copy();
                    var loopBody = AnalyzeStatement(loop.Statement, bodyScope);
                    scope.Flow.Merge(entryScope.Flow, bodyScope.Flow);
                    return [new(StatementBlockKind.Body, [loopBody])];
                default:
                    int firstAccess = tables.Accesses.Count;
                    tables.AnalyzeStatement(statement, context);
                    inspection.Inspect(statement, context.Id, tables.Accesses.Skip(firstAccess));
                    return [];
            }
        }

        private StatementBlock Body(StatementList list, ExecutionScope scope) =>
            new(StatementBlockKind.Body, AnalyzeList(list.Statements, scope));
    }
}

internal sealed record ExecutionScope(int Id, bool IsTrigger, TemporaryTableFlow Flow)
{
    public ExecutionScope Copy() => this with { Flow = Flow.Copy() };
}

internal sealed record StatementContext(int Id, ExecutionScope Scope);
