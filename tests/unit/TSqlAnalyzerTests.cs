using SQLExplorer.Analysis;
using SQLExplorer.Parser;
using Xunit;

namespace SQLExplorer.Tests;

public sealed class TSqlAnalyzerTests
{
    [Fact]
    public void KeepsIfBranchesSeparateAndTracksPossibleProducersAfterTheMerge()
    {
        const string source = """
            IF EXISTS (SELECT 1 FROM inventory.Control)
            BEGIN
                SELECT ItemId INTO #Picked FROM inventory.Available;
            END
            ELSE
                SELECT ItemId FROM #Picked;
            INSERT INTO #Picked SELECT ItemId FROM inventory.Manual;
            SELECT ItemId FROM #Picked;
            """;
        var result = Analyze(source);
        var root = Assert.Single(result.Batches).Statements;
        var conditional = root[0];
        Assert.Equal(new[] { StatementBlockKind.Then, StatementBlockKind.Else }, conditional.Blocks.Select(block => block.Kind));
        var predicateRead = Assert.Single(result.Accesses, access => access.StatementId == conditional.Id);
        Assert.Equal("inventory.Control", result.Relations.Single(relation => relation.Id == predicateRead.RelationId).Name);

        var elseStatement = Assert.Single(conditional.Blocks[1].Statements);
        var elseRead = Assert.Single(result.Accesses, access => access.StatementId == elseStatement.Id);
        Assert.DoesNotContain(result.Dependencies, edge => edge.ToAccessId == elseRead.Id);

        var mergedRead = Assert.Single(result.Accesses, access => access.StatementId == root[2].Id);
        Assert.Equal(2, result.Dependencies.Count(edge => edge.Kind == DependencyKind.PossibleProducer
            && edge.ToAccessId == mergedRead.Id));
        Assert.Equal(new[] { elseStatement.Id, root[2].Id }, result.Diagnostics.Select(diagnostic => diagnostic.StatementId));
        Assert.All(result.Diagnostics, diagnostic => Assert.Equal(AnalysisDiagnosticKind.UnresolvedBinding, diagnostic.Kind));
    }

    [Fact]
    public void ResolvesCteNamesOnlyInTheirStatementAndPreservesQualifiedNames()
    {
        const string source = """
            WITH Shared AS (SELECT Id FROM dbo.Shared), NextCte AS (SELECT Id FROM Shared)
            SELECT Id INTO #Result FROM NextCte;
            WITH Shared AS (SELECT Id FROM [source].[Other.Name])
            SELECT Id FROM Shared;
            SELECT Id FROM Shared;
            """;
        var result = Analyze(source);
        var shared = result.Relations.Where(relation => relation.Name == "Shared").ToArray();
        Assert.Equal(new[] { RelationKind.Cte, RelationKind.Cte, RelationKind.Table }, shared.Select(relation => relation.Kind));
        Assert.NotEqual(shared[0].ScopeId, shared[1].ScopeId);
        Assert.Contains(result.Relations, relation => relation is { Name: "dbo.Shared", Kind: RelationKind.Table });
        Assert.Contains(result.Relations, relation => relation is { Name: "[source].[Other.Name]", Kind: RelationKind.Table });
        Assert.Equal(3, result.Dependencies.Count(edge => edge.Kind == DependencyKind.CteDefinition));
        Assert.DoesNotContain(result.Dependencies, edge => edge.Kind == DependencyKind.RecursiveReference);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ScopesTemporaryTablesAcrossBatchesAndStoredProcedures()
    {
        const string source = """
            SELECT 1 AS Id INTO #Local;
            GO
            CREATE PROCEDURE dbo.PreviewOther AS SELECT Id FROM #Local;
            GO
            SELECT Id FROM #LOCAL;
            DROP TABLE #Local;
            SELECT Id FROM #Local;
            """;
        var result = Analyze(source);
        Assert.Equal(3, result.Batches.Count);
        Assert.Equal(2, result.Relations.Count);
        var moduleRead = result.Accesses[1];
        var sessionRead = result.Accesses[2];
        var afterDrop = result.Accesses[3];
        Assert.NotEqual(result.Accesses[0].RelationId, moduleRead.RelationId);
        Assert.Equal(result.Accesses[0].RelationId, sessionRead.RelationId);
        Assert.Equal(new DataDependency(result.Accesses[0].Id, sessionRead.Id, DependencyKind.PossibleProducer),
            Assert.Single(result.Dependencies));
        Assert.Equal(new[] { moduleRead.StatementId, afterDrop.StatementId },
            result.Diagnostics.Select(diagnostic => diagnostic.StatementId));
    }

    [Fact]
    public void ReportsOpaqueAndUnsupportedSqlWithSourceEvidence()
    {
        const string source = """
            EXEC(N'SELECT * FROM dbo.InsideString');
            UPDATE x SET Id = 1 FROM dbo.Existing AS x;
            SELECT * FROM dbo.RowsForPreview() AS p;
            """;
        var result = Analyze(source);
        Assert.Empty(result.Accesses);
        Assert.Empty(result.Relations);
        Assert.Equal(new[] { AnalysisDiagnosticKind.OpaqueExecution, AnalysisDiagnosticKind.UnsupportedSyntax,
            AnalysisDiagnosticKind.UnsupportedSyntax }, result.Diagnostics.Select(diagnostic => diagnostic.Kind));
        var span = Assert.IsType<SourceSpan>(result.Diagnostics[2].Span);
        Assert.Equal("dbo.RowsForPreview() AS p", source.Substring(span.Start.Offset, span.Length));
    }

    [Fact]
    public void TracksInsertOutputAndDiscardsProducersAfterTruncatingATemporaryTable()
    {
        const string source = """
            CREATE TABLE #Audit (ItemId int);
            INSERT inventory.Archive (ItemId)
                OUTPUT inserted.ItemId INTO #Audit
                SELECT ItemId FROM inventory.Available;
            SELECT ItemId FROM #Audit;
            TRUNCATE TABLE #Audit;
            SELECT ItemId FROM #Audit;
            """;
        var result = Analyze(source);
        Assert.Empty(result.Diagnostics);
        var audit = Assert.Single(result.Relations, relation => relation.Name == "#Audit");
        var auditAccesses = result.Accesses.Where(access => access.RelationId == audit.Id).ToArray();
        Assert.Equal(new[] { AccessKind.Write, AccessKind.Read, AccessKind.Read }, auditAccesses.Select(access => access.Kind));
        var producer = Assert.Single(result.Dependencies, edge => edge.Kind == DependencyKind.PossibleProducer);
        Assert.Equal(auditAccesses[0].Id, producer.FromAccessId);
        Assert.Equal(auditAccesses[1].Id, producer.ToAccessId);
        var archive = Assert.Single(result.Relations, relation => relation.Name == "inventory.Archive");
        var archiveWrite = Assert.Single(result.Accesses, access => access.RelationId == archive.Id);
        Assert.Equal(AccessKind.Write, archiveWrite.Kind);
        var available = Assert.Single(result.Relations, relation => relation.Name == "inventory.Available");
        int read = Assert.Single(result.Accesses, access => access.RelationId == available.Id).Id;
        Assert.Contains(new DataDependency(read, auditAccesses[0].Id, DependencyKind.InputToOutput), result.Dependencies);
        Assert.Contains(new DataDependency(read, archiveWrite.Id, DependencyKind.InputToOutput), result.Dependencies);
    }

    [Fact]
    public void RetainsParseDiagnosticsWithoutDerivingAccessesFromARecoveredAst()
    {
        var parse = TSqlScriptParser.Parse("SELECT * FROM dbo.Valid; SELECT + ;");
        var result = TSqlAnalyzer.Analyze(parse);

        Assert.Same(parse, result.Parse);
        Assert.NotEmpty(result.Parse.Diagnostics);
        Assert.Empty(result.Batches);
        Assert.Empty(result.Accesses);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void LeavesWildcardArityAndDerivedAliasesUnresolved()
    {
        const string source = """
            INSERT dbo.Target (Id, Code) SELECT src.*, 'x' FROM dbo.Source AS src;
            SELECT outerItem.Id, (SELECT x.Id FROM dbo.InnerItem AS x) AS Nested
            FROM (SELECT x.Id FROM dbo.OtherItem AS x) AS outerItem;
            """;
        var result = Analyze(source);
        var identifiers = Assert.Single(result.Batches).Statements.Select(statement => statement.Id).ToArray();
        var insert = result.Mappings.Where(mapping => mapping.StatementId == identifiers[0]).ToArray();
        Assert.Equal(2, insert.Length);
        Assert.All(insert, mapping => Assert.Null(mapping.TargetName));
        Assert.Null(Assert.Single(insert[0].References).AccessId);
        var select = result.Mappings.Where(mapping => mapping.StatementId == identifiers[1]).ToArray();
        Assert.Equal(new[] { "Id", "Nested" }, select.Select(mapping => mapping.TargetName));
        Assert.All(select, mapping => Assert.Null(Assert.Single(mapping.References).AccessId));
    }

    private static AnalysisResult Analyze(string source)
    {
        var result = TSqlAnalyzer.Analyze(TSqlScriptParser.Parse(source));
        Assert.Empty(result.Parse.Diagnostics);
        return result;
    }
}
