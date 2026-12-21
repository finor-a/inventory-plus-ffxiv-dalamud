namespace InventoryPlus;

internal enum Operation { RetainerSale, VendorSale, Discard, Entrust, Retrieve }

internal readonly record struct Scope(ulong Character, ulong Retainer, uint Territory, ushort Shop, ushort RetainerWindow,
    ushort ArmouryWindow = 0)
{
    internal bool Armoury => ArmouryWindow != 0;
}

// Same order as AddonArmouryBoard.TabIndex and ItemOrderModule.ArmourySorter.
// The last tab (soul crystals), legacy waist and worn equipment are deliberately absent.
internal sealed record GearTab(int Container, string Name, string Token, int Capacity = 35)
{
    internal static readonly GearTab[] Tabs =
    [
        new(3500, "Main hand", "mh", 50), new(3201, "Head", "head"), new(3202, "Body", "body"),
        new(3203, "Hands", "hands"), new(3205, "Legs", "legs"), new(3206, "Feet", "feet"),
        new(3200, "Off hand", "oh"), new(3207, "Ears", "ears"), new(3208, "Neck", "neck"),
        new(3209, "Wrists", "wrists"), new(3300, "Rings", "rings", 50)
    ];
    internal static GearTab? At(int index) => (uint)index < Tabs.Length ? Tabs[index] : null;
    internal static GearTab? Find(int container)
    {
        if (container is >= 3200 and <= 3500)
            foreach (var tab in Tabs) if (tab.Container == container) return tab;
        return null;
    }
}

internal readonly record struct Slot(int Container, int Index)
{
    internal bool IsRetainer => Container is >= 10000 and <= 10006;
    internal bool IsArmoury => GearTab.Find(Container) != null;
    internal bool Supported => Index >= 0 && (Container is >= 0 and < 4 || IsRetainer
        ? Index < 35 : Index < (GearTab.Find(Container)?.Capacity ?? 0));
    internal string Label => GearTab.Find(Container) is {} tab ? $"{tab.Name}.{Index+1:00}" : $"{(IsRetainer ? "R" : "B")}{Container % 10000 + 1}.{Index + 1:00}";
}

// A slot is only a location. Never reuse a selection when its contents have changed.
internal readonly record struct Fingerprint(Slot Slot, uint Id, int Count, byte Flags,
    ushort Condition = 0, ushort Bond = 0, ulong Crafter = 0, uint Glamour = 0, ushort Dye = 0,
    ushort M0 = 0, ushort M1 = 0, ushort M2 = 0, ushort M3 = 0, ushort M4 = 0, ulong Grades = 0)
{
    internal bool Hq => (Flags & 1) != 0;
    internal bool Melded => (M0 | M1 | M2 | M3 | M4) != 0;
}
internal sealed record Info(string Name, string Category, uint Icon, uint Price, bool Gear,
    bool Unique, bool Indisposable, byte Rarity, uint Level, bool Marketable = false);
internal sealed record Stack(Fingerprint Key, Info Item, bool Gearset = false)
{
    internal Slot Location => Key.Slot;
    internal string Name => Item.Name + (Key.Hq ? " [HQ]" : "");
    internal long Value => (long)Item.Price * Key.Count;
    internal bool Matches(string filter) => filter.Length == 0 ||
        Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        Item.Category.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
        Key.Id.ToString() == filter;
}

internal sealed class Rules
{
    public HashSet<uint> Locked { get; set; } = new();
    public bool ProtectHq { get; set; } = true;
    public bool ProtectEquipment { get; set; } = true;
    public bool ProtectRare { get; set; } = true;
    public bool AllowUniqueDiscard { get; set; }
    public int StackLimit { get; set; } = 10000;

    internal string? Block(Stack s, Operation action, Scope scope)
    {
        if (scope.Character == 0 || !s.Location.Supported || s.Key.Id == 0 || s.Key.Count < 1)
            return "Invalid slot";
        if (scope.Armoury != s.Location.IsArmoury) return "Inventory changed";
        if (scope.Armoury && (action != Operation.Discard || !s.Item.Gear || s.Key.Count != 1 ||
            scope.Retainer != 0 || scope.RetainerWindow != 0 || scope.Shop != 0))
            return "Invalid Armoury Chest action";
        if (Locked.Contains(s.Key.Id)) return "Locked";
        bool ret = s.Location.IsRetainer;
        if (action is Operation.RetainerSale or Operation.Entrust or Operation.Retrieve)
        {
            if (scope.Retainer == 0 || scope.RetainerWindow == 0 || scope.Shop != 0)
                return "Open retainer inventory";
            if (action == Operation.Entrust && ret) return "Choose player stacks";
            if (action == Operation.Retrieve && !ret) return "Choose retainer stacks";
            if (action != Operation.RetainerSale) return null;
        }
        else if (ret) return "Retrieve first";
        else if (action == Operation.VendorSale && (scope.Shop == 0 || scope.Retainer != 0))
            return "Open a gil shop";
        else if (action == Operation.Discard && (scope.Shop != 0 || scope.RetainerWindow != 0))
            return "Close shop or retainer";

        if (s.Item.Indisposable) return "Indisposable";
        if (s.Item.Unique && (action != Operation.Discard || !AllowUniqueDiscard)) return "Unique";
        if (s.Gearset) return "Gear set";
        if (s.Key.Melded) return "Materia";
        if (s.Key.Glamour != 0 || s.Key.Dye != 0) return "Glamour or dye";
        if ((s.Key.Flags & ~1) != 0) return "Special item";
        if (s.Key.Hq && ProtectHq) return "HQ";
        if (s.Item.Gear && ProtectEquipment) return "Equipment";
        if (s.Item.Rarity > 1 && ProtectRare) return "Rare";
        if (s.Value >= StackLimit && StackLimit > 0) return "Gil limit";
        if (action != Operation.Discard && s.Item.Price == 0) return "No NPC price";
        return null;
    }
}

internal sealed class Selection
{
    internal readonly Dictionary<Slot, Stack> Marked = new();
    private Fingerprint? anchor;
    internal bool IsMarked(Stack s) => Marked.TryGetValue(s.Location, out var saved) && saved.Key == s.Key;
    internal void Clear() { Marked.Clear(); anchor = null; }
    internal void RemoveChanged(IReadOnlyDictionary<Slot, Stack> current)
    {
        foreach (var (slot, saved) in Marked)
            if (!current.TryGetValue(slot, out var live) || live.Key != saved.Key) Marked.Remove(slot);
        if (anchor is {} a && (!current.TryGetValue(a.Slot, out var found) || found.Key != a)) anchor = null;
    }
    internal void Toggle(Stack item)
    {
        if (!IsMarked(item)) Marked[item.Location] = item;
        else Marked.Remove(item.Location);
        anchor = item.Key;
    }
    internal void Add(IEnumerable<Stack> items)
    {
        foreach (var item in items) Marked[item.Location] = item;
    }
    internal void Click(Stack item, IReadOnlyList<Stack?> order, bool range, string filter)
    {
        if (range && anchor is {} a && a.Slot.IsRetainer == item.Location.IsRetainer &&
            ((!a.Slot.IsArmoury && !item.Location.IsArmoury) || a.Slot.Container == item.Location.Container))
        {
            int from = -1, to = -1;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i]?.Key == a) from = i;
                if (order[i]?.Key == item.Key) to = i;
            }
            if (from >= 0 && to >= 0)
            {
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                    if (order[i] is {} entry && entry.Matches(filter)) Marked[entry.Location] = entry;
                return;
            }
        }
        Toggle(item);
    }
}

internal static class GridMatch
{
    // A native sort changes the display order without changing physical slots.
    // Require a complete permutation before putting interactive cells over gear.
    internal static Stack?[]? GearOrder(Stack?[] physical, ReadOnlySpan<int> positions)
    {
        if (physical.Length is not (35 or 50) || physical.Length != positions.Length) return null;
        var sorted = new Stack?[physical.Length];
        ulong seen = 0;
        for (int i = 0; i < positions.Length; i++)
        {
            int slot = positions[i];
            if ((uint)slot >= physical.Length || (seen & (1UL << slot)) != 0) return null;
            seen |= 1UL << slot;
            sorted[i] = physical[slot];
        }
        return sorted;
    }

    // Match a visible grid against the current display order, never a fixed page number.
    // Two pages with identical icons cannot be distinguished safely.
    internal static int FindPage(ReadOnlySpan<int> icons, IReadOnlyList<Stack?> order)
    {
        if (icons.Length is not (25 or 35 or 50) || order.Count % icons.Length != 0) return -1;
        int result = -1;
        for (int offset = 0; offset < order.Count; offset += icons.Length)
        {
            bool matches = true, occupied = false;
            for (int i = 0; i < icons.Length; i++)
            {
                int icon = icons[i];
                var slot = order[offset + i];
                if (slot == null)
                {
                    if (icon > 0) { matches = false; break; }
                    continue;
                }
                if (icon <= 0 || (icon != slot.Item.Icon && !(slot.Key.Hq && icon == slot.Item.Icon + 1_000_000)))
                { matches = false; break; }
                occupied = true;
            }
            if (!matches || !occupied) continue;
            if (result != -1) return -1;
            result = offset;
        }
        return result;
    }
}

// One request in flight. A timer may stop a batch but can never count as a successful action.
internal sealed class Batch
{
    public readonly Scope Scope;
    public readonly Operation Action;
    public readonly Stack[] Items;
    public int Done { get; private set; }
    public bool Waiting { get; private set; }
    public string? Error { get; private set; }
    public bool Finished => Error != null || Done == Items.Length;
    private long next;
    private long sentAt;

    public Batch(Scope scope, Operation action, IEnumerable<Stack> items)
    {
        Scope = scope;
        Action = action;
        Items = items.ToArray();
        if (Items.Length == 0 || Items.Select(x => x.Location).Distinct().Count() != Items.Length)
            throw new ArgumentException("Expected a non-empty list of unique slots.");
    }

    public void Tick(long now, Scope scope, Rules rules, Func<Slot, (bool loaded, Stack? item)> read,
                     bool blocked, Func<Stack, Operation, string?> send)
    {
        if (Finished) return;
        if (scope != Scope) { Error = "Inventory session changed."; return; }
        var wanted = Items[Done];
        var (loaded, current) = read(wanted.Location);
        if (!loaded) { Error = "Source bag unavailable."; return; }
        if (Waiting)
        {
            if (current == null)
            {
                Done++;
                Waiting = false;
                next = now + 500;
                return;
            }
            if (current.Key != wanted.Key) { Error = "Source changed unexpectedly."; return; }
            if (now - sentAt >= 15000) Error = "No response. Check your bag. No retry was sent.";
            return;
        }
        if (now < next) return;
        if (blocked) { Error = "Another menu is open."; return; }
        if (current == null || current.Key != wanted.Key) { Error = "Stack changed. Review again."; return; }
        Error = rules.Block(current, Action, scope);
        if (Error != null) return;
        Waiting = true;
        sentAt = now;
        Error = send(current, Action);
    }
}

internal static class SortPlan
{
    internal static readonly string[] Names = ["Category", "Stack size", "Item level", "HQ", "Equipment level", "Materia", "Spiritbond", "Item ID"];
    private static readonly string[] Tokens = ["category", "stack", "ilv", "hq", "lv", "materia", "spiritbond", "id"];
    public static string[] Commands(bool retainer, int primary, bool descending, int secondary)
        => Commands(retainer ? "retainer" : "inventory", primary, descending, secondary);

    internal static string[] GearCommands(GearTab? tab, int primary, bool descending, int secondary)
        => Commands(tab?.Token ?? "armoury", primary, descending, secondary);

    private static string[] Commands(string bag, int primary, bool descending, int secondary)
    {
        var lines = new List<string> { $"/itemsort clear {bag}", $"/itemsort condition {bag} {Tokens[primary]} {(descending ? "des" : "asc")}" };
        if (secondary >= 0 && secondary != primary)
            lines.Add($"/itemsort condition {bag} {Tokens[secondary]} asc");
        lines.Add($"/itemsort execute {bag}");
        return lines.ToArray();
    }
}
