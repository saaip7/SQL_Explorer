using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SQLExplorer.Parser;

public readonly record struct SourcePosition(int Offset, int Line, int Column);

public readonly record struct SourceSpan(SourcePosition Start, SourcePosition End)
{
    public int Length => End.Offset - Start.Offset;
}

public sealed record SyntaxDiagnostic(int Number, string Message, SourcePosition Position);

public sealed record StatementSyntax(string Kind, SourceSpan? Span);

public sealed record BatchSyntax(IReadOnlyList<StatementSyntax> Statements);

public sealed record ParseResult(
    string Source,
    TSqlScript? Script,
    IReadOnlyList<SyntaxDiagnostic> Diagnostics,
    IReadOnlyList<BatchSyntax> Batches)
{
    public bool Succeeded => Script is not null && Diagnostics.Count == 0;
}
