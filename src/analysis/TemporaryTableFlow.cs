namespace SQLExplorer.Analysis;

internal sealed class TemporaryTableFlow(int? tableScope)
{
    private readonly Dictionary<int, Producers> byRelation = [];

    // A missing producer can be supplied by the caller or an execution path outside this analysis.
    private static readonly Producers Unknown = new([], MayBeExternal: true);

    public int? TableScope { get; set; } = tableScope;

    public Producers GetProducers(int relationId) => byRelation.GetValueOrDefault(relationId, Unknown);

    public void RecordWrite(int relationId, int accessId, bool createsTable)
    {
        var previous = GetProducers(relationId);
        byRelation[relationId] = createsTable
            ? new([accessId], MayBeExternal: false)
            : new([.. previous.AccessIds, accessId], previous.MayBeExternal);
    }

    public void Forget(int relationId) => byRelation.Remove(relationId);

    public void DeclareEmpty(int relationId) => byRelation[relationId] = new([], MayBeExternal: false);

    public void ForgetAll() => byRelation.Clear();

    public void MarkUnknownChanges()
    {
        foreach (int relationId in byRelation.Keys.ToArray())
        {
            byRelation[relationId] = byRelation[relationId] with { MayBeExternal = true };
        }
    }

    public TemporaryTableFlow Copy()
    {
        var copy = new TemporaryTableFlow(TableScope);
        foreach (var entry in byRelation)
        {
            copy.byRelation.Add(entry.Key, entry.Value);
        }

        return copy;
    }

    public void Merge(TemporaryTableFlow first, TemporaryTableFlow second)
    {
        TableScope = first.TableScope == second.TableScope ? first.TableScope : null;
        byRelation.Clear();
        foreach (int relationId in first.byRelation.Keys.Union(second.byRelation.Keys))
        {
            var left = first.GetProducers(relationId);
            var right = second.GetProducers(relationId);
            byRelation.Add(relationId, new(
                left.AccessIds.Union(right.AccessIds).ToArray(), left.MayBeExternal || right.MayBeExternal));
        }
    }

    public sealed record Producers(IReadOnlyList<int> AccessIds, bool MayBeExternal);
}
