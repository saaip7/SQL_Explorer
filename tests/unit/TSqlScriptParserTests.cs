using Microsoft.SqlServer.TransactSql.ScriptDom;
using SQLExplorer.Parser;
using Xunit;

namespace SQLExplorer.Tests;

public sealed class TSqlScriptParserTests
{
    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void PreservesSourceAndUtf16SpansAcrossBatches(string newline)
    {
        const string first = "SELECT N'😀', /* keep this */ [Item Id]";
        const string from = "FROM [inventory].[Item Ledger];";
        const string second = "SELECT \"Quoted Identifier\";";
        string source = string.Join(newline,
            "-- header", $"SELECT N'😀'; {first}", from, "GO", second, "-- tail");

        var result = TSqlScriptParser.Parse(source);

        Assert.True(result.Succeeded);
        Assert.Equal(source, result.Source);
        Assert.Equal(2, result.Batches.Count);
        Assert.Contains(result.Script!.ScriptTokenStream, token => token.Text == "-- header");
        Assert.Contains(result.Script.ScriptTokenStream, token => token.Text == "/* keep this */");

        var statement = result.Batches[0].Statements[1];
        Assert.Equal(nameof(SelectStatement), statement.Kind);
        var span = Assert.IsType<SourceSpan>(statement.Span);
        int start = source.IndexOf(first, StringComparison.Ordinal);
        string expectedFragment = first + newline + from;
        Assert.Equal(new SourcePosition(start, 2, "SELECT N'😀'; ".Length + 1), span.Start);
        Assert.Equal(new SourcePosition(start + expectedFragment.Length, 3, from.Length + 1), span.End);
        Assert.Equal(expectedFragment, source.Substring(span.Start.Offset, span.Length));

        var secondBatch = Assert.Single(result.Batches[1].Statements);
        var secondSpan = Assert.IsType<SourceSpan>(secondBatch.Span);
        Assert.Equal(new SourcePosition(source.IndexOf(second, StringComparison.Ordinal), 5, 1), secondSpan.Start);
        Assert.Equal(second, source.Substring(secondSpan.Start.Offset, secondSpan.Length));
        var secondSelect = Assert.IsType<SelectStatement>(Assert.Single(result.Script.Batches[1].Statements));
        var query = Assert.IsType<QuerySpecification>(secondSelect.QueryExpression);
        var projection = Assert.IsType<SelectScalarExpression>(Assert.Single(query.SelectElements));
        Assert.IsType<ColumnReferenceExpression>(projection.Expression);
    }

    [Fact]
    public void ReportsSyntaxErrorsAtOriginalLocation()
    {
        const string source = "SELECT 1;\r\nSELECT (2 + );\r\nGO\r\nSELECT 3;";

        var result = TSqlScriptParser.Parse(source);

        Assert.False(result.Succeeded);
        Assert.Equal(source, result.Source);
        Assert.Contains(result.Diagnostics, error =>
            error.Number > 0 && !string.IsNullOrWhiteSpace(error.Message)
            && error.Position == new SourcePosition(source.IndexOf(')'), 2, 13));
    }

    [Fact]
    public void AcceptsACommentOnlyScript()
    {
        const string source = "-- nothing to run\r\n";

        var result = TSqlScriptParser.Parse(source);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Batches.SelectMany(batch => batch.Statements));
        Assert.Equal(source, result.Source);
    }
}
