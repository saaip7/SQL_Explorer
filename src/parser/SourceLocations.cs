using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SQLExplorer.Parser;

public sealed class SourceLocations(string source)
{
    private readonly List<int> lineStarts = GetLineStarts(source);

    public string GetText(SourceSpan span) => source.Substring(span.Start.Offset, span.Length);

    public SourceSpan? GetSpan(TSqlFragment fragment)
    {
        int start = fragment.StartOffset;
        int length = fragment.FragmentLength;
        if (start < 0 || length <= 0 || start > source.Length - length)
        {
            return null;
        }

        return new SourceSpan(GetPosition(start), GetPosition(start + length));
    }

    private SourcePosition GetPosition(int offset)
    {
        int index = lineStarts.BinarySearch(offset);
        if (index < 0)
        {
            index = ~index - 1;
        }

        return new SourcePosition(offset, index + 1, offset - lineStarts[index] + 1);
    }

    private static List<int> GetLineStarts(string source)
    {
        var starts = new List<int> { 0 };
        for (int index = 0; index < source.Length; index++)
        {
            switch (source[index])
            {
                case '\r' when index + 1 < source.Length && source[index + 1] == '\n':
                    index++;
                    starts.Add(index + 1);
                    break;
                case '\r':
                case '\n':
                    starts.Add(index + 1);
                    break;
            }
        }

        return starts;
    }
}
