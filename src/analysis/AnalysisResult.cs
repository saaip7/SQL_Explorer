using SQLExplorer.Parser;

namespace SQLExplorer.Analysis;

public sealed record AnalysisResult(
    ParseResult Parse,
    IReadOnlyList<StatementBatch> Batches,
    IReadOnlyList<Relation> Relations,
    IReadOnlyList<RelationAccess> Accesses,
    IReadOnlyList<DataDependency> Dependencies,
    IReadOnlyList<AnalysisDiagnostic> Diagnostics,
    IReadOnlyList<ClauseDetail> Clauses,
    IReadOnlyList<FieldMapping> Mappings);

public sealed record StatementBatch(int Number, IReadOnlyList<StatementNode> Statements);

public sealed record StatementNode(int Id, string Kind, SourceSpan? Span, IReadOnlyList<StatementBlock> Blocks);

public sealed record StatementBlock(StatementBlockKind Kind, IReadOnlyList<StatementNode> Statements);

public enum StatementBlockKind { Body, Then, Else, Try, Catch }

public sealed record Relation(int Id, string Name, RelationKind Kind, int ScopeId);

public enum RelationKind { Table, TemporaryTable, Cte }

public sealed record RelationAccess(
    int Id, int StatementId, int RelationId, AccessKind Kind, SourceSpan? Span, string? Alias = null);

public enum AccessKind { Read, Write }

public sealed record DataDependency(int FromAccessId, int ToAccessId, DependencyKind Kind);

public enum DependencyKind { InputToOutput, PossibleProducer, CteDefinition, RecursiveReference }

public sealed record AnalysisDiagnostic(
    AnalysisDiagnosticKind Kind, int StatementId, string Message, SourceSpan? Span);

public enum AnalysisDiagnosticKind { UnsupportedSyntax, UnresolvedBinding, OpaqueExecution, LimitedControlFlow }

public sealed record ClauseDetail(int StatementId, string Label, SourceSpan? Span, SourceSpan? Condition = null);

public sealed record FieldMapping(int StatementId, int Branch, int Ordinal, string? TargetName,
    SourceSpan? Expression, IReadOnlyList<FieldReference> References);

public sealed record FieldReference(SourceSpan? Span, int? AccessId);
