using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InventoryPlus;

public sealed partial class Plugin
{
    private readonly MarketClient prices = new();
    private static readonly string[] PriceSorts =
        ["Stack: high first", "Unit: high first", "Stack: low first", "Unit: low first", "Name", "Quantity"];
    private bool marketOpen, onlyPriced, focusMarket;
    private int marketSource, marketSort;
    private string marketFilter = "";
    private long nextQuoteCheck;
    private Snapshot? pricedBags;
    private (int source, int sort, int revision, string filter, bool priced, bool hideProhibited) lastView;
    private Fingerprint? marketClick;
    private string marketWarning = "";
    private MarketRow[] visibleRows = [];
    private long marketTotal, visibleTotal;
    private int stackCount, pricedCount, eligibleCount;

    private void OpenMarket()
    {
        marketOpen = focusMarket = true;
        markMode = false;
        drag = null;
        nextScan = nextQuoteCheck = 0;
    }

    private void CloseMarket()
    {
        prices.Cancel();
        marketOpen = focusMarket = false;
        marketClick = null;
        marketWarning = "";
        pricedBags = null;
        visibleRows = [];
    }

    // Validate the exact slot on the next framework tick, after the session check.
    private void ApplyMarketClick(Func<Slot, (bool loaded, Stack? item)> read, bool busy)
    {
        if (marketClick is not {} key) return;
        marketClick = null;
        if (!marketOpen || !Idle || drag != null || !key.Slot.Supported ||
            (key.Slot.IsRetainer && scope.Retainer == 0)) return;
        if (busy || Environment.TickCount64 < sortCooldown)
        {
            marketWarning = "Inventory is busy. Click again when ready.";
            return;
        }
        var (loaded, live) = read(key.Slot);
        nextScan = 0;
        if (!loaded || live == null || live.Key != key)
        {
            marketWarning = "Stack changed. Check the refreshed list and click again.";
            return;
        }
        marketWarning = "";
        selection.Toggle(live);
        retainer = live.Location.IsRetainer;
        section = 0;
        open = true;
        note = "";
    }

    private string DisplayLocation(Stack stack)
    {
        var isRetainer = stack.Location.IsRetainer;
        int index = Array.FindIndex(bags.Order(isRetainer), s => s?.Key == stack.Key);
        if (index < 0) return stack.Location.Label;
        int size = isRetainer ? retainerPageSize : 35;
        return $"{(isRetainer ? "Retainer" : "My bags")}  /  Page {index / size + 1}, slot {index % size + 1}";
    }

    private void MarketButton()
    {
        ImGui.Separator();
        if (ImGui.Button("Market value")) OpenMarket();
        Hint("View estimates and mark stacks. Sends home world and item IDs to Universalis.");
        if (prices.World == 0 || prices.World != bags.HomeWorld || bags.Bags.Length != 140)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("Universalis  /  Home world");
            return;
        }
        long total = 0;
        int known = 0, count = 0;
        foreach (var stack in bags.Bags)
        {
            if (stack == null) continue;
            count++;
            if (!MarketRow.Eligible(stack) || !prices.Prices.TryGetValue(stack.Key.Id, out var quote)) continue;
            if ((stack.Key.Hq ? quote.Hq : quote.Nq) is not int unit) continue;
            total += (long)unit * stack.Key.Count;
            known++;
        }
        if (ImGui.GetContentRegionAvail().X > Unit * 36) ImGui.SameLine();
        if (known == 0) ImGui.TextDisabled("My bags  /  No prices yet");
        else ImGui.TextColored(Gold, $"My bags  ~ {total:N0} gil  ({known}/{count})" +
            (prices.Error.Length > 0 ? "  cached" : ""));
        Hint("Cached estimate before tax for all player bags. Open Market value to refresh.");
    }

    private string MarketHint(Stack item)
    {
        if (prices.World == 0 || prices.World != bags.HomeWorld) return "";
        var quote = MarketRow.Evaluate(item, prices.Prices);
        return quote.Unit == null ? "" : $"\nMarket ~ {quote.Unit:N0} each ({quote.Total:N0} gil)  /  {bags.WorldName}";
    }

    private void DrawMarket()
    {
        var view = ImGui.GetMainViewport();
        var size = Vector2.Min(new Vector2(47 * Unit, 27 * Unit), view.WorkSize * .95f);
        ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(Vector2.Min(size, new Vector2(39 * Unit, 17 * Unit)), view.WorkSize);
        if (focusMarket)
        {
            ImGui.SetNextWindowFocus();
            focusMarket = false;
        }
        var shown = ImGui.Begin("Market value###InventoryPlusMarket", ref marketOpen, ImGuiWindowFlags.NoCollapse);
        try
        {
            if (shown && marketOpen) MarketPanel();
        }
        finally { ImGui.End(); }
        if (!marketOpen) CloseMarket();
    }

    private void MarketPanel()
    {
        long now = Environment.TickCount64;
        prices.Poll(now);
        if (scope.Retainer == 0) marketSource = 0;
        else
        {
            if (ImGui.RadioButton("My bags", marketSource == 0)) marketSource = 0;
            ImGui.SameLine();
            if (ImGui.RadioButton("Retainer", marketSource == 1)) marketSource = 1;
            Hint(retainerName);
            ImGui.SameLine();
            if (ImGui.RadioButton("Both", marketSource == 2)) marketSource = 2;
            if (marketSource != lastView.source) nextQuoteCheck = 0;
        }
        if (active != null || arranging != null || sort != null || now < sortCooldown ||
            (marketSource != 1 && bags.Bags.Length != 140) ||
            (marketSource != 0 && bags.Retainer.Length != 175))
        {
            ImGui.TextDisabled("Waiting for inventory to settle...");
            return;
        }
        if (bags.HomeWorld == 0) { ImGui.TextDisabled("Waiting for home world..."); return; }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Mint, $"{bags.WorldName}  /  Universalis");
        Hint("Home world. Only world and item IDs are sent. Quotes are cached for five minutes.");
        ImGui.SameLine();
        bool waiting = now < prices.RetryAfter;
        ImGui.BeginDisabled(prices.Busy || waiting);
        var refresh = prices.Busy ? "Loading..." : waiting ? $"Refresh ({(prices.RetryAfter - now + 999)/1000}s)" : "Refresh";
        bool force = ImGui.Button(refresh);
        ImGui.EndDisabled();

        IEnumerable<Stack> Source() => (marketSource switch
        {
            1 => bags.Retainer.AsEnumerable(),
            2 => bags.Bags.Concat(bags.Retainer),
            _ => bags.Bags.AsEnumerable()
        }).OfType<Stack>();

        if (force || prices.World != bags.HomeWorld || (now >= nextQuoteCheck && !prices.Busy && !waiting && prices.Error.Length == 0))
        {
            prices.Request(bags.HomeWorld, Source(), now, force);
            nextQuoteCheck = now + 5000;
        }

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 13 * Unit);
        ImGui.InputTextWithHint("##marketSearch", "Name, category or ID", ref marketFilter, 96);
        KeepInputPointerStable();
        ImGui.SameLine();
        ImGui.SetNextItemWidth(12 * Unit);
        ImGui.Combo("##marketSort", ref marketSort, PriceSorts, PriceSorts.Length);
        bool hide = cfg.HideMarketProhibited;
        if (ImGui.Checkbox("Hide market prohibited", ref hide))
        {
            cfg.HideMarketProhibited = hide;
            Save();
        }
        Hint("Hide prohibited and bound items, including used furnishings. Tradable stacks without a price stay visible.");
        ImGui.SameLine();
        ImGui.Checkbox("Priced only", ref onlyPriced);
        Hint("Hide stacks with no known price. The inventory estimate stays unchanged.");

        var key = (marketSource, marketSort, prices.Revision, marketFilter, onlyPriced, hide);
        if (pricedBags != bags || lastView != key)
        {
            var rows = Source().Select(s => MarketRow.Evaluate(s, prices.Prices)).ToArray();
            stackCount = rows.Length;
            eligibleCount = rows.Count(x => MarketRow.Eligible(x.Stack));
            pricedCount = rows.Count(x => x.Unit != null);
            marketTotal = rows.Sum(x => x.Total ?? 0);
            visibleRows = MarketRow.Sort(rows.Where(x => x.Matches(marketFilter, onlyPriced, hide)), marketSort);
            visibleTotal = visibleRows.Sum(x => x.Total ?? 0);
            lastView = key;
            pricedBags = bags;
        }

        ImGui.Separator();
        if (pricedCount > 0) ImGui.TextColored(Gold, $"Estimated value   ~ {marketTotal:N0} gil");
        else ImGui.TextDisabled(prices.Busy ? "Fetching prices..." : "No known prices");
        ImGui.SameLine();
        ImGui.TextDisabled($"{pricedCount}/{stackCount} stacks priced");
        Hint($"{stackCount-eligibleCount} not marketable. {eligibleCount-pricedCount} missing prices.");
        if (visibleRows.Length != stackCount)
            ImGui.TextColored(Mint, $"Showing {visibleRows.Length} stacks   /   {visibleTotal:N0} gil priced");
        if (prices.Error.Length > 0) ImGui.TextWrapped(prices.Error);
        if (marketWarning.Length > 0) ImGui.TextWrapped(marketWarning);
        ImGui.TextDisabled(Idle ? "Lowest listing before tax  /  Click a row to mark or unmark" : "Finish the review to change marks.");
        Hint("Listing prices can be stale. The estimated value assumes every unit sells at that price.");
        if (visibleRows.Length == 0) { ImGui.TextDisabled("No matching stacks."); return; }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY |
            ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("##InventoryPlusPrices", 3, flags, new Vector2(0, -1))) return;
        try
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn("Qty", ImGuiTableColumnFlags.WidthFixed, 3.2f * Unit);
            ImGui.TableSetupColumn("Each (stack)   /   gil", ImGuiTableColumnFlags.WidthFixed, 16 * Unit);
            ImGui.TableHeadersRow();
            foreach (var row in visibleRows)
            {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, Unit + ImGui.GetStyle().CellPadding.Y * 2);
                ImGui.TableSetColumnIndex(0);
                if (!ImGui.IsRectVisible(new Vector2(Unit, Unit))) continue;
                var s = row.Stack;
                var start = ImGui.GetCursorScreenPos();
                bool marked = selection.IsMarked(s);
                ImGui.PushID(s.Location.Container * 35 + s.Location.Index);
                // A replacement in the same slot must not inherit a held mouse press.
                ImGui.PushID(s.Key.GetHashCode());
                ImGui.PushStyleColor(ImGuiCol.Header, 0x994a4022);
                // Selectable expands by half the item spacing. Match the table's row padding.
                var style = ImGui.GetStyle();
                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, style.CellPadding.Y * 2));
                var rowFlags = ImGuiSelectableFlags.SpanAllColumns |
                    (Idle ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled);
                if (ImGui.Selectable("##marketMark", marked, rowFlags, new Vector2(0, Unit)) && Idle)
                    marketClick = s.Key;
                ImGui.PopStyleVar();
                ImGui.PopStyleColor();
                ImGui.PopID();
                ImGui.PopID();
                ImGui.SetCursorScreenPos(start);
                if (marketSource == 2)
                {
                    ImGui.TextColored(s.Location.IsRetainer ? Gold : Mint, s.Location.IsRetainer ? "R" : "B");
                    Hint(s.Location.IsRetainer ? "Retainer" : "My bags");
                    ImGui.SameLine();
                }
                ImGui.TextUnformatted(s.Name);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{s.Name}\n{DisplayLocation(s)}\n{s.Item.Category}  /  ID {s.Key.Id}\nNPC base: {s.Value:N0} gil");
                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted($"{s.Key.Count:N0}");
                ImGui.TableSetColumnIndex(2);
                if (row.Unit == null) ImGui.TextDisabled(row.Status);
                else
                {
                    ImGui.TextColored(Gold, $"{row.Unit:N0}  ({row.Total:N0})");
                    if (ImGui.IsItemHovered())
                    {
                        var uploaded = row.Uploaded is > 0 and < 253402300800000
                            ? DateTimeOffset.FromUnixTimeMilliseconds(row.Uploaded).ToLocalTime().ToString("g")
                            : "Unknown";
                        ImGui.SetTooltip($"{s.Key.Count:N0} x {row.Unit:N0} = {row.Total:N0} gil\nLast world upload: {uploaded}");
                    }
                }
            }
        }
        finally { ImGui.EndTable(); }
    }
}
