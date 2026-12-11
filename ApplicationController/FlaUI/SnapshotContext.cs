namespace ApplicationController.FlaUI;

public partial class SnapshotBuilder
{
    private sealed class SnapshotContext(int maxDepth, int maxItems, bool includeOffscreen, bool interactiveOnly, int rowOffset, int? rowLimit)
    {
        public int MaxDepth { get; } = maxDepth;
        public int MaxItems { get; } = maxItems;
        public bool IncludeOffscreen { get; } = includeOffscreen;
        public bool InteractiveOnly { get; } = interactiveOnly;
        public int RowOffset { get; } = rowOffset;
        public int? RowLimit { get; } = rowLimit;
        public int ItemCount { get; set; }
        public bool ItemLimitReached { get; set; }
    }

}
