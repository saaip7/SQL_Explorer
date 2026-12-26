using SQLExplorer.Analysis;
using SQLExplorer.Parser;

namespace SQLExplorer.Api;

internal sealed record AnalyzeRequest(string? Name, string? Sql);

internal sealed record ViewerDocument(
    string SchemaVersion,
    string Dialect,
    SourceDocument Source,
    IReadOnlyList<SyntaxDiagnostic> SyntaxDiagnostics,
    IReadOnlyList<AnalysisDiagnostic> AnalysisDiagnostics,
    IReadOnlyList<StatementBatch> Batches,
    IReadOnlyList<Relation> Relations,
    IReadOnlyList<RelationAccess> Accesses,
    IReadOnlyList<DataDependency> Dependencies,
    IReadOnlyList<ClauseDetail> Clauses,
    IReadOnlyList<FieldMapping> Mappings)
{
    public static ViewerDocument Create(string name, AnalysisResult result) => new(
        "0.1", TSqlScriptParser.Dialect, new SourceDocument(name, result.Parse.Source),
        result.Parse.Diagnostics, result.Diagnostics, result.Batches, result.Relations, result.Accesses,
        result.Dependencies, result.Clauses, result.Mappings);
}

internal sealed record SourceDocument(string Name, string Text);
