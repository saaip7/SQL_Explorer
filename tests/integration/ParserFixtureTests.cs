using Microsoft.SqlServer.TransactSql.ScriptDom;
using SQLExplorer.Parser;
using Xunit;
using Xunit.Abstractions;

namespace SQLExplorer.Tests;

public sealed class ParserFixtureTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("simple-v1.sql", false)]
    [InlineData("simple-v2.sql", true)]
    public void ParsesPublicFixtureAndReflectsChangesInItsAst(string file, bool expanded)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "public", file);
        var result = ParseFixture(path);
        var procedure = Assert.IsType<CreateOrAlterProcedureStatement>(
            Assert.Single(Assert.Single(result.Script!.Batches).Statements));
        var body = Assert.IsType<BeginEndBlockStatement>(Assert.Single(procedure.StatementList.Statements));
        Assert.Collection(body.StatementList.Statements,
            statement => Assert.IsType<SelectStatement>(statement),
            statement => Assert.IsType<InsertStatement>(statement));

        var nodes = new SyntaxNodes(procedure);
        Assert.Contains(nodes.OfType<QualifiedJoin>(), join => join.QualifiedJoinType == QualifiedJoinType.Inner);
        Assert.Equal(expanded, nodes.OfType<QualifiedJoin>().Any(join => join.QualifiedJoinType == QualifiedJoinType.LeftOuter));
        Assert.Equal(expanded, nodes.OfType<SearchedCaseExpression>().Any());
        Assert.Equal(expanded, nodes.OfType<WhereClause>().Any());
        Assert.Equal(expanded ? 3 : 2, Assert.Single(nodes.OfType<InsertSpecification>()).Columns.Count);
        Assert.Equal(new[] { nameof(CreateOrAlterProcedureStatement), nameof(BeginEndBlockStatement),
            nameof(SelectStatement), nameof(InsertStatement) },
            Assert.Single(result.Batches).Statements.Select(statement => statement.Kind));
    }

    [PrivateFixtureFact]
    public void ParsesPrivateFixtureAndRecognizesComplexTsql()
    {
        var result = ParseFixture(PrivateFixtureFactAttribute.FindFixture()!);
        var procedure = Assert.IsType<CreateOrAlterProcedureStatement>(
            Assert.Single(Assert.Single(result.Script!.Batches).Statements));
        var nodes = new SyntaxNodes(procedure);

        Assert.Contains(nodes.OfType<UnqualifiedJoin>(), join => join.UnqualifiedJoinType == UnqualifiedJoinType.CrossApply);
        Assert.Contains(nodes.OfType<UnqualifiedJoin>(), join => join.UnqualifiedJoinType == UnqualifiedJoinType.OuterApply);
        Assert.NotEmpty(nodes.OfType<OverClause>());

        var cte = Assert.Single(nodes.OfType<CommonTableExpression>());
        var union = Assert.IsType<BinaryQueryExpression>(cte.QueryExpression);
        Assert.Equal(BinaryQueryExpressionType.Union, union.BinaryQueryExpressionType);
        Assert.True(union.All);
        Assert.Contains(new SyntaxNodes(union.SecondQueryExpression).OfType<NamedTableReference>(),
            table => table.SchemaObject.Identifiers.Count == 1
                && table.SchemaObject.BaseIdentifier.Value == cte.ExpressionName.Value);

        var tryCatch = Assert.Single(nodes.OfType<TryCatchStatement>());
        Assert.Contains(tryCatch.TryStatements.Statements, statement => statement is BeginTransactionStatement);
        Assert.NotEmpty(tryCatch.CatchStatements.Statements);
        Assert.Contains(Assert.Single(result.Batches).Statements, statement => statement.Kind == nameof(TryCatchStatement));
    }

    private ParseResult ParseFixture(string path)
    {
        var result = TSqlScriptParser.Parse(File.ReadAllText(path));
        output.WriteLine($"{Path.GetFileName(path)} - {result.Diagnostics.Count} syntax diagnostics, {result.Batches.Count} AST batches");
        foreach (var diagnostic in result.Diagnostics)
        {
            output.WriteLine($"  {diagnostic.Position.Line}:{diagnostic.Position.Column} SQL{diagnostic.Number}: {diagnostic.Message}");
        }

        Assert.True(result.Succeeded);
        Assert.Contains(result.Script!.ScriptTokenStream, token => token.TokenType == TSqlTokenType.Go);
        foreach (var batch in result.Batches)
        {
            output.WriteLine($"  {batch.Statements.Count} statement nodes");
            foreach (var statement in batch.Statements)
            {
                var span = Assert.IsType<SourceSpan>(statement.Span);
                Assert.InRange(span.Start.Offset, 0, result.Source.Length - 1);
                Assert.InRange(span.End.Offset, span.Start.Offset + 1, result.Source.Length);
                output.WriteLine($"  {statement.Kind,-32} {span.Start.Line}:{span.Start.Column}-{span.End.Line}:{span.End.Column} [{span.Start.Offset}, {span.End.Offset})");
            }
        }

        return result;
    }

    private sealed class SyntaxNodes : TSqlFragmentVisitor
    {
        private readonly List<TSqlFragment> fragments = [];

        public SyntaxNodes(TSqlFragment root) => root.Accept(this);

        public override void Visit(TSqlFragment fragment) => fragments.Add(fragment);

        public IEnumerable<T> OfType<T>() where T : TSqlFragment => fragments.OfType<T>();
    }
}

internal sealed class PrivateFixtureFactAttribute : FactAttribute
{
    public PrivateFixtureFactAttribute()
    {
        if (FindFixture() is null)
        {
            Skip = "The local private SQL fixture is absent.";
        }
    }

    public static string? FindFixture()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "fixtures", "private", "PTPPM11",
                "01_PTPPM11_FLTASKL_TRANSFORM.sql");
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
