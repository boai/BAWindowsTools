namespace BAWindowsTools.Sdk;

public enum DebloatItemState
{
    Unknown = 0,
    Applied = 1,
    NotApplied = 2,
    Mixed = 3
}

public sealed record DebloatItemStateResult(DebloatItem Item, DebloatItemState State);

public sealed record DebloatResult(
    int AppliedItems,
    int FailedItems,
    IReadOnlyList<Guid> ChangeRecordIds);
