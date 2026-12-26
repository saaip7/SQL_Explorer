using SQLExplorer.Analysis;
using SQLExplorer.Parser;
using Xunit;

namespace SQLExplorer.Tests;

public sealed class AnalysisFixtureTests
{
    [Theory]
    [InlineData("simple-v1.sql", false)]
    [InlineData("simple-v2.sql", true)]
    public void ResolvesInputTablesAndTemporaryTableDependencies(string file, bool expanded)
    {
        var result = Analyze(ReadPublic(file));
        var procedure = Assert.Single(Assert.Single(result.Batches).Statements);
        Assert.Equal("CreateOrAlterProcedureStatement", procedure.Kind);
        var block = Assert.Single(Assert.Single(procedure.Blocks).Statements);
        Assert.Equal("BeginEndBlockStatement", block.Kind);
        var body = Assert.Single(block.Blocks);
        Assert.Equal(StatementBlockKind.Body, body.Kind);
        Assert.Equal(new[] { "SelectStatement", "InsertStatement" }, body.Statements.Select(statement => statement.Kind));

        var work = Assert.Single(Accesses(result, "#Work", AccessKind.Write));
        Assert.Equal(expanded ? ["dbo.Material", "dbo.MaterialText", "dbo.PlantMaterial"] : ["dbo.Material", "dbo.PlantMaterial"],
            InputNames(result, work));
        Assert.Equal("m", Assert.Single(Accesses(result, "dbo.Material", AccessKind.Read)).Alias);
        Assert.Equal(body.Statements[0].Id, work.StatementId);
        var workRead = Assert.Single(Accesses(result, "#Work", AccessKind.Read));
        Assert.Equal(work.Id, Assert.Single(Incoming(result, workRead, DependencyKind.PossibleProducer)).Id);
        var target = Assert.Single(Accesses(result, "dbo.Result", AccessKind.Write));
        Assert.Equal(body.Statements[1].Id, target.StatementId);
        Assert.Equal(workRead.Id, Assert.Single(Incoming(result, target, DependencyKind.InputToOutput)).Id);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ExposesPublicFixtureClausesExpressionsAndConservativeBindings()
    {
        var result = Analyze(ReadPublic("simple-v2.sql"));
        string Fragment(SourceSpan? span) => span is { } range
            ? result.Parse.Source.Substring(range.Start.Offset, range.Length) : "";

        var outerJoin = Assert.Single(result.Clauses, clause => clause.Label == "LEFT JOIN");
        Assert.Contains("dbo.MaterialText", Fragment(outerJoin.Span), StringComparison.Ordinal);
        Assert.Equal("t.MaterialId = m.MaterialId", Fragment(outerJoin.Condition));
        var filter = Assert.Single(result.Clauses, clause => clause.Label == "WHERE");
        Assert.Equal("p.PlantCode <> ''", Fragment(filter.Condition));
        Assert.Single(result.Clauses, clause => clause.Label == "CASE");

        var outputs = result.Mappings.Where(mapping => mapping.StatementId == outerJoin.StatementId).ToArray();
        var materialId = Assert.Single(outputs, mapping => mapping.TargetName == "MaterialId");
        var materialRef = Assert.Single(materialId.References);
        Assert.Equal("m.MaterialId", Fragment(materialRef.Span));
        Assert.Equal(Assert.Single(Accesses(result, "dbo.Material", AccessKind.Read)).Id, materialRef.AccessId);
        var description = Assert.Single(outputs, mapping => mapping.TargetName == "Description");
        Assert.StartsWith("CASE WHEN", Fragment(description.Expression));
        Assert.All(description.References, reference =>
            Assert.Equal(Assert.Single(Accesses(result, "dbo.MaterialText", AccessKind.Read)).Id, reference.AccessId));

        var target = Assert.Single(Accesses(result, "dbo.Result", AccessKind.Write));
        var insertMappings = result.Mappings.Where(mapping => mapping.StatementId == target.StatementId).ToArray();
        Assert.Equal(new[] { "MaterialId", "PlantCode", "Description" }, insertMappings.Select(mapping => mapping.TargetName));
        Assert.All(insertMappings, mapping => Assert.Null(Assert.Single(mapping.References).AccessId));
    }

    [PrivateFixtureFact]
    public void DerivesPrivateFixtureBranchesCteAndRepeatedWrites()
    {
        var result = Analyze(File.ReadAllText(PrivateFixtureFactAttribute.FindFixture()!));
        var permanentReads = result.Accesses.Where(access => access.Kind == AccessKind.Read)
            .Select(access => RelationFor(result, access)).Where(relation => relation.Kind == RelationKind.Table)
            .Select(relation => relation.Name).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "REFEREN.PM_PLANNER_GROUP_MAP", "REFEREN.PM_WORK_CENTER_MAP", "STAGING.CRHD",
            "STAGING.ESLL", "STAGING.MPOS", "STAGING.PLAS", "STAGING.PLKO", "STAGING.PLMZ", "STAGING.PLPO",
            "STAGING.STPO", "STAGING.TAPL" }, permanentReads);
        Assert.Equal(14, result.Relations.Count(relation => relation.Kind == RelationKind.TemporaryTable));

        Assert.Equal(new[] { "#CRHD", "#MPOS", "#PLKO", "#TAPL", "REFEREN.PM_PLANNER_GROUP_MAP", "REFEREN.PM_WORK_CENTER_MAP" },
            InputNames(result, Assert.Single(Accesses(result, "#Header", AccessKind.Write))));
        Assert.Equal(new[] { "#Header", "#PLAS", "#PLPO" },
            InputNames(result, Assert.Single(Accesses(result, "#Operation", AccessKind.Write))));

        var cte = Assert.Single(result.Relations, relation => relation.Kind == RelationKind.Cte);
        Assert.Equal("Packages", cte.Name);
        var definition = Assert.Single(Accesses(result, cte.Name, AccessKind.Write));
        Assert.Equal(new[] { "#ESLL", "#Operation", "Packages" }, InputNames(result, definition));
        var recursion = Assert.Single(result.Dependencies, edge => edge.Kind == DependencyKind.RecursiveReference);
        Assert.Equal(definition.Id, recursion.FromAccessId);
        Assert.Equal(cte.Id, result.Accesses.Single(access => access.Id == recursion.ToAccessId).RelationId);
        var packageWrite = Assert.Single(Accesses(result, "#Packages", AccessKind.Write));
        var cteRead = Assert.Single(Incoming(result, packageWrite, DependencyKind.InputToOutput));
        Assert.Equal(definition.Id, Assert.Single(Incoming(result, cteRead, DependencyKind.CteDefinition)).Id);

        var serviceWrites = Accesses(result, "#Service", AccessKind.Write).ToArray();
        Assert.Equal(2, serviceWrites.Length);
        foreach (var write in serviceWrites)
        {
            Assert.Equal(new[] { "#ESLL", "#Operation", "#Packages" }, InputNames(result, write));
        }
        var serviceRead = Assert.Single(Accesses(result, "#Service", AccessKind.Read));
        Assert.Equal(serviceWrites.Select(write => write.Id),
            Incoming(result, serviceRead, DependencyKind.PossibleProducer).Select(access => access.Id));
        Assert.Equal(new[] { "#Operation", "#PLMZ", "#STPO" },
            InputNames(result, Assert.Single(Accesses(result, "#Component", AccessKind.Write))));

        var procedure = Assert.Single(Assert.Single(result.Batches).Statements);
        var procedureBody = Assert.Single(Assert.Single(procedure.Blocks).Statements);
        var sequence = Assert.Single(procedureBody.Blocks).Statements;
        int tryIndex = sequence.ToList().FindIndex(statement => statement.Kind == "TryCatchStatement");
        Assert.True(tryIndex > 0);
        var startLogging = sequence[tryIndex - 1];
        Assert.Equal("ExecuteStatement", startLogging.Kind);
        Assert.DoesNotContain(result.Accesses, access => access.StatementId == startLogging.Id);
        var tryCatch = sequence[tryIndex];
        Assert.Equal(new[] { StatementBlockKind.Try, StatementBlockKind.Catch }, tryCatch.Blocks.Select(block => block.Kind));
        Assert.Equal(13, tryCatch.Span!.Value.Start.Line);
        var transaction = tryCatch.Blocks[0].Statements.SkipWhile(statement => statement.Kind != "BeginTransactionStatement")
            .Skip(1).TakeWhile(statement => statement.Kind != "CommitTransactionStatement").ToArray();
        var targets = result.Accesses.Where(access => access.Kind == AccessKind.Write
            && RelationFor(result, access).Kind == RelationKind.Table).ToArray();
        Assert.Equal(new[] { "MASTER", "OPERATION", "SERVICE", "COMPONENT" },
            targets.Select(access => RelationFor(result, access).Name.Replace("TRNSFRM.PTPPM11_FLTASKL_", "")));
        Assert.Equal(new[] { "#Header", "#Operation", "#Service", "#Component" },
            targets.Select(access => Assert.Single(InputNames(result, access))));
        Assert.Equal(transaction.Where(statement => statement.Kind == "InsertStatement").Select(statement => statement.Id),
            targets.Select(target => target.StatementId));
        Assert.Equal(3, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, diagnostic => Assert.Equal(AnalysisDiagnosticKind.OpaqueExecution, diagnostic.Kind));
        Assert.Contains(result.Clauses, clause => clause.Label == "CROSS APPLY");
        Assert.Contains(result.Clauses, clause => clause.Label == "OUTER APPLY");
        Assert.Contains(result.Clauses, clause => clause.Label == "WINDOW");
        Assert.Contains(result.Clauses, clause => clause.Label == "AGGREGATE");
    }

    [Fact]
    public void RebuildsDependenciesWhenTemporaryAndTargetNamesChange()
    {
        string source = ReadPublic("simple-v1.sql")
            .Replace("#Work", "[#Renamed Work]", StringComparison.Ordinal)
            .Replace("dbo.Result", "[output].[Renamed.Result]", StringComparison.Ordinal);

        var result = Analyze(source);
        var target = Assert.Single(Accesses(result, "[output].[Renamed.Result]", AccessKind.Write));
        var input = Assert.Single(Incoming(result, target, DependencyKind.InputToOutput));
        Assert.Equal("[#Renamed Work]", RelationFor(result, input).Name);
        var producer = Assert.Single(Incoming(result, input, DependencyKind.PossibleProducer));
        Assert.Equal(new[] { "dbo.Material", "dbo.PlantMaterial" }, InputNames(result, producer));
        Assert.DoesNotContain(result.Relations, relation => relation.Name is "#Work" or "dbo.Result");
    }

    private static string ReadPublic(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "public", file));

    private static AnalysisResult Analyze(string source)
    {
        var result = TSqlAnalyzer.Analyze(TSqlScriptParser.Parse(source));
        Assert.Empty(result.Parse.Diagnostics);
        return result;
    }

    private static IEnumerable<RelationAccess> Accesses(AnalysisResult result, string name, AccessKind kind) =>
        result.Accesses.Where(access => access.Kind == kind && RelationFor(result, access).Name == name);

    private static IEnumerable<RelationAccess> Incoming(AnalysisResult result, RelationAccess to, DependencyKind kind) =>
        result.Dependencies.Where(edge => edge.ToAccessId == to.Id && edge.Kind == kind)
            .Select(edge => result.Accesses.Single(access => access.Id == edge.FromAccessId));

    private static string[] InputNames(AnalysisResult result, RelationAccess to) =>
        Incoming(result, to, DependencyKind.InputToOutput).Select(access => RelationFor(result, access).Name)
            .Distinct().Order(StringComparer.Ordinal).ToArray();

    private static Relation RelationFor(AnalysisResult result, RelationAccess access) =>
        result.Relations.Single(relation => relation.Id == access.RelationId);
}
