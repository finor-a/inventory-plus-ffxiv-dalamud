using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InventoryPlus;

public sealed partial class Plugin
{
    private sealed record Drag(bool Retainer, Vector2 Start, Stack? Source, bool Range, int Page, ushort Grid);
    private Drag? drag;
    private bool needGrid;
    private const uint Mint = 0xffc7e770, Gold = 0xff77c7fd, Coral = 0xff8a91ff, Muted = 0xffbbb1a7;
    private const ImGuiWindowFlags OverlayFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
        ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBackground |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;

    private void Draw()
    {
        if (fault || scope == default) return;
        try
        {
            lastDraw = Environment.TickCount64;
            var io = ImGui.GetIO();
            needGrid = Idle && lastDraw >= sortCooldown && (open || io.KeyCtrl || io.KeyShift || drag != null);
            if (needGrid && !game.Busy())
                PaintGrids(game.Grids(bags, scope), io.KeyCtrl, io.KeyShift);
            else drag = null;

            if (marketOpen) DrawMarket();

            var view = ImGui.GetMainViewport();
            float unit = ImGui.GetFontSize();
            float width = Math.Min(unit * 46, view.Size.X - 28);
            float height = Math.Min(Line * (width < unit * 40 ? 25 : 15) + 2 * unit, view.Size.Y - 36);
            var pos = view.Pos + anchor;
            if (open)
            {
                var min = view.Pos + game.BagMin;
                var max = view.Pos + game.BagMax;
                if (max.Y + height + 12 <= view.Pos.Y + view.Size.Y)
                    pos = new Vector2(min.X, max.Y + 6);
                else if (min.Y - height - 12 >= view.Pos.Y)
                    pos = new Vector2(min.X, min.Y - height - 6);
                else if (max.X + width + 12 <= view.Pos.X + view.Size.X)
                    pos = new Vector2(max.X + 6, min.Y);
                else if (min.X - width - 12 >= view.Pos.X)
                    pos = new Vector2(min.X - width - 6, min.Y);
                else pos = new Vector2(view.Pos.X + (view.Size.X - width) / 2, view.Pos.Y + view.Size.Y - height - 8);
            }
            else if (pos.X + unit * 6 > view.Pos.X + view.Size.X)
                pos.X = Math.Max(view.Pos.X + 8, view.Pos.X + game.BagMin.X - unit * 6);
            pos = Vector2.Clamp(pos, view.Pos + new Vector2(6),
                view.Pos + Vector2.Max(new Vector2(6), view.Size - new Vector2(open ? width : 6 * unit, open ? height : 3 * unit)));
            if (!open)
            {
                if (!cfg.ShowBadge) return;
                ImGui.SetNextWindowPos(pos);
                if (ImGui.Begin("##InventoryPlusBadge", OverlayFlags | ImGuiWindowFlags.AlwaysAutoResize))
                {
                    if (ImGui.Button("Select +")) { open = true; section = 0; markMode = true; nextScan = 0; }
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip("Mark items in your bags or Armoury Chest. You can also use Ctrl + click.");
                }
                ImGui.End();
                return;
            }

            ImGui.SetNextWindowPos(pos, ImGuiCond.Appearing);
            ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, Math.Max(unit * 9, view.Size.Y - 36)));
            bool visible = ImGui.Begin("InventoryPlus###InventoryPlusTools", ref open, ImGuiWindowFlags.AlwaysAutoResize |
                ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings);
            try
            {
                if (visible && open)
                {
                    if (arranging is {} run) SortProgress(run);
                    else if (active is {} batch) Progress(batch);
                    else if (review is {} plan) Review(plan);
                    else Panel();
                    if (note.Length > 0) { ImGui.Separator(); ImGui.TextWrapped(note); }
                    var win = ImGui.GetWindowPos();
                    var size = ImGui.GetWindowSize();
                    if (win.Y + size.Y > view.Pos.Y + view.Size.Y - 4 && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
                        ImGui.SetWindowPos(new Vector2(win.X, Math.Max(view.Pos.Y + 4, view.Pos.Y + view.Size.Y - size.Y - 6)));
                }
            }
            finally { ImGui.End(); }
            if (!open) { Stop("Panel closed."); markMode = armed = false; filter = ""; section = 0; }
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void PaintGrids(List<Grid> grids, bool ctrl, bool shift)
    {
        var draw = ImGui.GetBackgroundDrawList();
        var mouse = ImGui.GetMousePos();
        var origin = ImGui.GetMainViewport().Pos;
        var local = mouse - origin;
        bool interactive = ctrl || shift || markMode || drag != null;
        mapped = retainerMapped = 0;
        bool held = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        bool hasSource = false;
        foreach (var grid in grids)
        {
            if (grid.Retainer) { retainerMapped++; retainerPageSize = grid.Cells.Length; } else mapped++;
            var order = bags.Order(grid.Retainer);
            var low = new Vector2(float.MaxValue);
            var high = new Vector2(float.MinValue);
            Stack? hover = null;
            bool pointed = false;
            for (int i = 0; i < grid.Cells.Length; i++)
            {
                var cell = grid.Cells[i];
                low = Vector2.Min(low, cell.Min);
                high = Vector2.Max(high, cell.Max);
                var item = order[grid.Offset + i];
                if (cell.Contains(local)) { hover = item; pointed = true; }
                if (item == null) continue;
                var a = origin + cell.Min + Vector2.One;
                var b = origin + cell.Max - Vector2.One;
                if (selection.IsMarked(item))
                {
                    draw.AddRectFilled(a, b, 0x555adbad, 4);
                    draw.AddRect(a, b, Mint, 4, ImDrawFlags.None, 2);
                    var p = new Vector2(b.X - 7, a.Y + 7);
                    draw.AddCircleFilled(p, 6, 0xff444126);
                    draw.AddLine(p + new Vector2(-3, 0), p + new Vector2(-1, 2), Mint, 1.8f);
                    draw.AddLine(p + new Vector2(-1, 2), p + new Vector2(3, -2), Mint, 1.8f);
                }
                else if (filter.Length > 0)
                {
                    if (item.Matches(filter)) draw.AddRect(a, b, Gold, 3, ImDrawFlags.None, 2);
                    else draw.AddRectFilled(a, b, 0x990c0906, 3);
                }
                if (Rules.Locked.Contains(item.Key.Id)) draw.AddCircleFilled(a + new Vector2(6), 4, Gold);
            }
            if (!interactive) continue;
            if (drag is {} d && d.Grid == grid.Id && d.Page == grid.Offset &&
                (d.Source == null || SelectionStillValid(d.Source, order, d.Page, grid.Cells.Length))) hasSource = true;
            ImGui.SetNextWindowPos(origin + low);
            ImGui.SetNextWindowSize(high - low);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            bool shown = ImGui.Begin($"##InventoryPlusGrid{grid.Id}", OverlayFlags);
            try
            {
                if (!shown) continue;
                ImGui.InvisibleButton("##slots", high - low);
                if (!ImGui.IsItemHovered() || !pointed) continue;
                if (hover != null)
                {
                    var item = hover;
                    ImGui.SetTooltip($"{item.Name}  x{item.Key.Count}\n{item.Item.Category}  |  {item.Value:N0} base gil" +
                        (scope.Armoury ? $"\niLv {item.Item.Level}  |  {Rules.Block(item, Operation.Discard, scope) ?? "Eligible for review"}" : MarketHint(item)) +
                        (Rules.Locked.Contains(item.Key.Id) ? "\nLocked" : ""));
                }
                if (ctrl && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.A, false))
                {
                    retainer = grid.Retainer;
                    SelectMatching(order);
                    section = 0;
                    open = true;
                }
                if (drag == null && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    drag = new Drag(grid.Retainer, local, hover, shift, grid.Offset, grid.Id);
                    retainer = grid.Retainer;
                    section = 0;
                    open = true;
                    hasSource = true;
                }
            }
            finally { ImGui.End(); ImGui.PopStyleVar(); }
        }
        if (drag is not {} start) return;
        if (!hasSource) { drag = null; return; }
        bool rectangle = Vector2.DistanceSquared(start.Start, local) > 36 && !start.Range;
        var min = Vector2.Min(start.Start, local);
        var max = Vector2.Max(start.Start, local);
        if (rectangle)
        {
            draw.AddRectFilled(origin + min, origin + max, 0x3381edca, 2);
            draw.AddRect(origin + min, origin + max, Mint, 2);
        }
        if (held) return;
        drag = null;
        if (!ImGui.IsMouseReleased(ImGuiMouseButton.Left)) return;
        var source = bags.Order(start.Retainer);
        if (!rectangle)
        {
            if (start.Source is {} s && s.Matches(filter)) selection.Click(s, source, start.Range, filter);
            return;
        }
        foreach (var g in grids.Where(g => g.Retainer == start.Retainer))
        for (int i = 0; i < g.Cells.Length; i++)
        {
            var c = g.Cells[i];
            if (c.Max.X < min.X || c.Min.X > max.X || c.Max.Y < min.Y || c.Min.Y > max.Y) continue;
            if (source[g.Offset + i] is {} entry && entry.Matches(filter))
                selection.Marked[entry.Location] = entry;
        }

        static bool SelectionStillValid(Stack s, Stack?[] order, int start, int count)
        {
            for (int i = start; i < start + count; i++)
                if (order[i]?.Key == s.Key) return true;
            return false;
        }
    }

    private void SelectMatching(Stack?[] order)
        => selection.Add(order.OfType<Stack>().Where(x => x.Matches(filter)));
}
