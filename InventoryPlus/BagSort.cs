namespace InventoryPlus;

internal readonly record struct Swap(int From, int To);
internal enum BagKey { Quantity, Name, Level, Category, Value, Quality, Id }
internal enum Layout { EachBag, SeparateBlocks, WholeInventory }

// Indices here are positions in the game's display order, never physical container numbers.
internal sealed class BagPlan
{
    internal static readonly string[] Names = ["Quantity", "Name", "Item level", "Category", "NPC stack value", "HQ", "Item ID"];
    internal readonly Stack?[] Original;
    internal readonly Stack?[] Result;
    internal readonly int PageSize;
    internal readonly List<Swap> Moves = new();
    internal int Skipped { get; private set; }
    internal int Pages => Original.Length / PageSize;

    internal BagPlan(Stack?[] items, int size, bool splitAtGaps, BagKey key, bool desc)
    {
        if (size is not (25 or 35) || items.Length == 0 || items.Length % size != 0)
            throw new ArgumentException("Incomplete bag layout.");
        PageSize = size;
        Original = items.ToArray();
        Result = items.ToArray();
        var group = new List<int>(size);
        for (int page = 0; page < items.Length; page += size)
        {
            for (int pos = page; pos < page + size; pos++)
            {
                if (items[pos] != null) group.Add(pos);
                else if (splitAtGaps) Flush();
            }
            Flush();
        }

        void Flush()
        {
            if (group.Count > 1) SortGroup(group, key, desc);
            group.Clear();
        }
    }

    private void SortGroup(List<int> indexes, BagKey key, bool desc)
    {
        int Compare(Stack x, Stack y) => key switch
        {
            BagKey.Quantity => x.Key.Count.CompareTo(y.Key.Count),
            BagKey.Name => StringComparer.OrdinalIgnoreCase.Compare(x.Item.Name, y.Item.Name),
            BagKey.Level => x.Item.Level.CompareTo(y.Item.Level),
            BagKey.Category => StringComparer.OrdinalIgnoreCase.Compare(x.Item.Category, y.Item.Category),
            BagKey.Value => x.Value.CompareTo(y.Value),
            BagKey.Quality => x.Key.Hq.CompareTo(y.Key.Hq),
            BagKey.Id => x.Key.Id.CompareTo(y.Key.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        // OrderBy is stable. A tie keeps the order established by the player's previous sort.
        var comparer = Comparer<Stack>.Create((x, y) => desc ? Compare(y, x) : Compare(x, y));
        var target = indexes.Select(i => Original[i]!).OrderBy(x => x, comparer).ToArray();
        for (int i = 0; i < indexes.Count; i++)
        {
            int dst = indexes[i];
            if (Result[dst]!.Key == target[i].Key) continue;
            int src = indexes.First(j => Result[j]!.Key == target[i].Key);
            if (Result[src]!.Key.Id != Result[dst]!.Key.Id)
                Exchange(src, dst);
            else
            {
                // Dragging two copies of one item together can merge them. Use a third occupied
                // position of another type from the SAME group and restore it immediately.
                int pivot = indexes.FirstOrDefault(j => Result[j]!.Key.Id != Result[src]!.Key.Id, -1);
                if (pivot == -1) { Skipped++; return; }
                Exchange(dst, pivot);
                Exchange(src, dst);
                Exchange(pivot, src);
            }
        }
        void Exchange(int a, int b)
        {
            Moves.Add(new Swap(a, b));
            (Result[a], Result[b]) = (Result[b], Result[a]);
        }
    }
}

// Permit either an exchange of the visible references or a physical exchange in the two slots.
// Subsequent requests always use the freshly observed locations and require an exact match.
internal sealed class BagRun(Scope scope, bool retainer, BagPlan plan)
{
    internal readonly Scope Session = scope;
    internal readonly bool Retainer = retainer;
    internal readonly BagPlan Plan = plan;
    private Fingerprint?[] expected = plan.Original.Select(x => x?.Key).ToArray();
    internal int Done { get; private set; }
    internal bool Waiting { get; private set; }
    internal string? Error { get; private set; }
    internal bool Finished => Error != null || Done == Plan.Moves.Count;
    internal long NextRead { get; private set; }
    private long sent;
    private long ready;

    internal void Tick(long now, Scope current, Stack?[] observed, bool blocked, Func<Stack, Stack, string?> send)
    {
        if (Finished) return;
        if (current != Session || Session.Character == 0 || Retainer && Session.Retainer == 0)
        { Error = "Inventory session changed."; return; }
        if (blocked) { Error = "Another menu is open."; return; }
        if (now < NextRead) return;
        NextRead = now + 55;
        if (observed.Length != expected.Length) { Error = "Bag layout unavailable."; return; }
        var (a, b) = Plan.Moves[Done];
        for (int i = 0; i < expected.Length; i++)
            if ((!Waiting || i != a && i != b) && expected[i] != observed[i]?.Key)
            { Error = "Inventory changed. Check the layout before continuing."; return; }
        if (observed[a] is not {} from || observed[b] is not {} to ||
            expected[a] is not {} left || expected[b] is not {} right ||
            a / Plan.PageSize != b / Plan.PageSize ||
            !from.Location.Supported || !to.Location.Supported ||
            from.Location.IsRetainer != Retainer || to.Location.IsRetainer != Retainer ||
            from.Location == to.Location || from.Key.Id == to.Key.Id)
        { Error = "Could not verify both stacks."; return; }

        if (Waiting)
        {
            if (from.Key == left && to.Key == right)
            {
                if (now - sent >= 4000) Error = "No swap observed. No retry was sent.";
                return;
            }
            if (!(from.Key == right && to.Key == left) &&
                !(from.Key == (right with { Slot = left.Slot }) && to.Key == (left with { Slot = right.Slot })))
            { Error = "Unexpected stack change. Stopped."; return; }
            expected[a] = from.Key;
            expected[b] = to.Key;
            Done++;
            Waiting = false;
            ready = Math.Max(sent + 220, now + 70);
            return;
        }
        if (now < ready) return;
        if (ready == 0) { ready = now + 180; return; } // Require a second stable sample after game Sort.
        sent = now;
        Waiting = true;
        Error = send(from, to);
    }
}
