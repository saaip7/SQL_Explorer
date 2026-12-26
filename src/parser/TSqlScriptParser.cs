using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SQLExplorer.Parser;

public static class TSqlScriptParser
{
    public const string Dialect = "tsql160";

    public static ParseResult Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var reader = new StringReader(source);
        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        var script = parser.Parse(reader, out var errors) as TSqlScript;
        var diagnostics = errors.Select(error => new SyntaxDiagnostic(
            error.Number, error.Message, new SourcePosition(error.Offset, error.Line, error.Column)))
            .ToArray();

        var batches = new List<BatchSyntax>();
        if (script is not null)
        {
            var locations = new SourceLocations(source);
            foreach (var batch in script.Batches)
            {
                var inventory = new StatementInventory(locations);
                batch.Accept(inventory);
                batches.Add(new BatchSyntax(inventory.Statements
                    .OrderBy(statement => statement.Span?.Start.Offset ?? int.MaxValue)
                    .ToArray()));
            }
        }

        return new ParseResult(source, script, diagnostics, batches.AsReadOnly());
    }

    private sealed class StatementInventory(SourceLocations locations) : TSqlFragmentVisitor
    {
        public List<StatementSyntax> Statements { get; } = [];

        public override void Visit(TSqlStatement node)
        {
            Statements.Add(new StatementSyntax(node.GetType().Name, locations.GetSpan(node)));
        }
    }
}
