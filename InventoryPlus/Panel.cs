using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InventoryPlus;

public sealed partial class Plugin
{
    private static readonly string[] SecondaryNames = ["None", .. SortPlan.Names];
    private static readonly string[] ViewNames = ["Marked order", "Name", "Quantity", "Base gil", "Item level", "Category"];
    private int viewSort;

    private static string Title(Operation op) => op switch
    {
        Operation.RetainerSale => "Have Retainer Sell Items",
        Operation.VendorSale => "Sell to NPC",
        Operation.Discard => "Discard",
        Operation.Retrieve => "Retrieve",
        Operation.Entrust => "Entrust",
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };

    private static float Unit => ImGui.GetFontSize();
    private static float Line => ImGui.GetFrameHeightWithSpacing();
    private static void Hint(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    // Keep the normal game pointer over our inputs without changing text focus
    // or Dalamud's shared cursor settings. Call immediately after each field.
    private static void KeepInputPointerStable()
    {
        if (ImGui.GetMouseCursor() == ImGuiMouseCursor.TextInput && ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
    }

    private static bool ActionButton(string label, bool warning = false)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, warning ? 0xff40366e : 0xff554b25);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, warning ? 0xff584997 : 0xff786630);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, warning ? 0xff352e50 : 0xff40381c);
        ImGui.PushStyleColor(ImGuiCol.Text, warning ? 0xffd5daff : 0xffe6ffba);
        bool clicked = ImGui.Button(label, new Vector2(-1, ImGui.GetFrameHeight() * 1.24f));
        ImGui.PopStyleColor(4);
        return clicked;
    }

    private static void Columns(string id, Action left, Action right, float rightUnits = 16.3f, float lines = 7.3f)
    {
        var avail = ImGui.GetContentRegionAvail().X;
        float height = Line * lines + ImGui.GetStyle().WindowPadding.Y * 2;
        bool vertical = avail < 38 * Unit;
        var width = vertical ? avail : avail - Unit * rightUnits - ImGui.GetStyle().ItemSpacing.X;
        if (ImGui.BeginChild(id + "Left", new Vector2(width, height), true)) left();
        ImGui.EndChild();
        if (!vertical) ImGui.SameLine();
        if (ImGui.BeginChild(id + "Right", new Vector2(0, height), true)) right();
        ImGui.EndChild();
    }
    private void Tab(string label, int index, float width)
    {
        bool current = section == index;
        ImGui.PushStyleColor(ImGuiCol.Button, current ? 0xff4a4022 : 0x00000000);
        if (current) ImGui.PushStyleColor(ImGuiCol.Text, Mint);
        if (ImGui.Button(label, new Vector2(width * Unit, ImGui.GetFrameHeight() * 1.32f)))
        {
            section = index;
            note = "";
            if (index != 0) { markMode = false; drag = null; }
        }
        ImGui.PopStyleColor(current ? 2 : 1);
        if (current)
        {
            var end = ImGui.GetItemRectMax();
            ImGui.GetWindowDrawList().AddLine(new Vector2(ImGui.GetItemRectMin().X, end.Y), end, Mint, 2);
        }
    }

    private void LiveSwitch()
    {
        float width = Math.Max(13.2f * Unit, ImGui.CalcTextSize("Live actions   OFF").X + ImGui.GetFrameHeight() + Unit * 2);
        float right = ImGui.GetWindowContentRegionMax().X;
        if (right - width > Unit * 27.5f) ImGui.SameLine(right - width);
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, ImGui.GetFrameHeight() * 1.32f);
        var draw = ImGui.GetWindowDrawList();
        var accent = armed ? Coral : Gold;
        draw.AddRectFilled(start, start + size, armed ? 0xff363061 : 0xff273746, 4);
        draw.AddRect(start, start + size, accent, 4, ImDrawFlags.None, 1.2f);
        ImGui.SetCursorScreenPos(start + new Vector2(0.52f * Unit, ImGui.GetFrameHeight() * 0.16f));
        ImGui.PushStyleColor(ImGuiCol.Text, accent);
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Coral);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, 0xff231e19);
        ImGui.PushStyleColor(ImGuiCol.Border, accent);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        if (ImGui.Checkbox(armed ? "Live actions   ON###LiveSwitch" : "Live actions   OFF###LiveSwitch", ref armed))
            note = "";
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        Hint("OFF: Preview only. ON: allow sorting, selling, discarding and transfers.\nSales, discard and transfers also require a separate confirmation.");
        ImGui.SetCursorScreenPos(start + new Vector2(0, size.Y));
        ImGui.Dummy(new Vector2(1,1));
    }

    private void Panel()
    {
        if (scope.Retainer == 0) retainer = false;
        Tab($"Selected ({selection.Marked.Count})###Selected", 0, 9.5f);
        ImGui.SameLine();
        Tab(scope.Armoury ? "Sort gear" : "Sort bags", 1, 7.2f);
        ImGui.SameLine();
        Tab("Protection", 2, 7.5f);
        LiveSwitch();
        ImGui.Separator();
        if (section == 2) { SettingsPanel(); return; }
        if (scope.Retainer != 0)
        {
            if (ImGui.RadioButton("My bags", !retainer)) { retainer = false; note = ""; }
            ImGui.SameLine();
            if (ImGui.RadioButton(retainerName.Length == 0 ? "Retainer" : $"Retainer: {retainerName}", retainer))
            { retainer = true; note = ""; }
            ImGui.SameLine();
            ImGui.TextDisabled(section == 0 ? "Filter source" : "Sort target");
        }
        if (section == 1 && scope.Armoury) ArmourySort();
        else if (section == 1) SortControls();
        else
        {
            SelectionPanel();
            if (!scope.Armoury) MarketButton();
        }
    }

    private void SelectionPanel()
    {
        var order = bags.Order(retainer);
        if (scope.Armoury)
        {
            ImGui.TextColored(Mint, "ARMOURY CHEST");
            ImGui.SameLine();
            ImGui.TextUnformatted(bags.Tab?.Name ?? "Choose an equipment tab");
            ImGui.SameLine();
            ImGui.Checkbox("Browse tab", ref browseGear);
            int other = selection.Marked.Values.Count(x => x.Location.Container != bags.Tab?.Container);
            if (other > 0) { ImGui.SameLine(); ImGui.TextColored(Gold, $"{other} marked in other tabs"); }
        }
        ImGui.Checkbox("Select mode", ref markMode);
        Hint("Click to mark, drag a box, or turn this off for ordinary game clicks.");
        bool narrow = ImGui.GetWindowWidth() < 40 * Unit;
        if (!narrow) ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Max(7 * Unit, ImGui.GetContentRegionAvail().X - 15.7f * Unit));
        ImGui.InputTextWithHint("##find", narrow ? "Filter" : "Name, category or ID", ref filter, 96);
        KeepInputPointerStable();
        ImGui.SameLine();
        if (ImGui.Button("Reset")) filter = "";
        ImGui.SameLine();
        int count = order.Count(s => s != null && s.Matches(filter));
        ImGui.BeginDisabled(count == 0);
        if (ImGui.Button($"Add matches ({count})", new Vector2(-1, 0))) SelectMatching(order);
        ImGui.EndDisabled();
        Hint(scope.Armoury ? "Adds matches from the active gear tab only. Other marks stay selected." : "Adds all matches from every page of the chosen source. Other marks stay selected.");

        Columns("selection", () =>
        {
            if (scope.Armoury && browseGear)
            {
                ImGui.TextColored(Mint, "CLICK TO MARK OR UNMARK");
                ImGui.Separator();
                foreach (var piece in order)
                {
                    if (piece == null || !piece.Matches(filter)) continue;
                    var reason = Rules.Block(piece, Operation.Discard, scope);
                    if (ImGui.Selectable($"iLv {piece.Item.Level}   {piece.Name}##{piece.Location.Label}", selection.IsMarked(piece)))
                        selection.Click(piece, order, ImGui.GetIO().KeyShift, filter);
                    Hint($"{piece.Location.Label}   |   {reason ?? "Eligible for review"}");
                }
                return;
            }
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Mint, "SELECTED STACKS");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.Combo("##listOrder", ref viewSort, ViewNames, ViewNames.Length);
            Hint("Display order only. Use the Sort tab to rearrange items in game.");
            ImGui.Separator();
            var items = selection.Marked.Values;
            if (items.Count == 0)
            {
                ImGui.Spacing();
                ImGui.TextWrapped(scope.Armoury ? "Mark gear in the chest or use Browse tab." : "Mark stacks in the game inventory.");
                ImGui.TextDisabled("Ctrl + click     Toggle a stack");
                ImGui.TextDisabled("Shift + click    Select a range");
                ImGui.TextDisabled("Ctrl + A          Add all matches");
                return;
            }
            var view = viewSort switch
            {
                1 => items.OrderBy(x => x.Name),
                2 => items.OrderByDescending(x => x.Key.Count),
                3 => items.OrderByDescending(x => x.Value),
                4 => items.OrderByDescending(x => x.Item.Level),
                5 => items.OrderBy(x => x.Item.Category),
                _ => items.AsEnumerable()
            };
            Rows(view, true);
        }, () =>
        {
            var items = selection.Marked.Values;
            ImGui.TextColored(armed ? Mint : Gold, armed ? "ACTIONS" : "PREVIEW ONLY");
            ImGui.TextUnformatted($"{items.Sum(x => (long)x.Key.Count):N0} items   /   {items.Sum(x => x.Value):N0} base gil");
            ImGui.Separator();
            ImGui.BeginDisabled(!Idle || items.Count == 0 || lastDraw < sortCooldown);
            if (scope.Retainer != 0)
            {
                if (ActionButton("Have Retainer Sell Items", true)) Plan(Operation.RetainerSale);
                Hint("Review a sale at NPC prices. No market listing.");
                if (ImGui.Button("Entrust", new Vector2((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2, 0)))
                    Plan(Operation.Entrust);
                ImGui.SameLine();
                if (ImGui.Button("Retrieve", new Vector2(-1, 0))) Plan(Operation.Retrieve);
            }
            else if (scope.Shop != 0)
            {
                if (ActionButton("Sell to NPC", true)) Plan(Operation.VendorSale);
            }
            else
            {
                if (ActionButton(scope.Armoury ? "Discard gear" : "Discard stacks", true)) Plan(Operation.Discard);
                if (scope.Armoury)
                {
                    int eligible = items.Count(x => Rules.Block(x, Operation.Discard, scope) == null);
                    ImGui.TextDisabled($"{eligible} eligible / {items.Count - eligible} protected");
                }
                else ImGui.TextDisabled("Open a gil shop to sell.");
            }
            if (ImGui.Button("Clear marks", new Vector2(-1, 0))) { selection.Clear(); note = ""; }
            ImGui.EndDisabled();
        });
        if (filter.Length > 0 && selection.Marked.Values.Any(x => !x.Matches(filter)))
            ImGui.TextColored(Gold, "Includes selected stacks outside the current filter.");
        else if (scope.Armoury)
            ImGui.TextWrapped(Rules.ProtectEquipment ? "Equipment is protected. Review Protection before discarding gear." :
                mapped == 0 ? "Grid not verified. Use Browse tab to mark gear." : "Add matches affects this tab. Discard reviews all marked tabs.");
        else if ((retainer ? retainerMapped : mapped) == 0 && lastDraw > sortCooldown)
            ImGui.TextWrapped("Unverified grid. Turn off Select mode and right-click an item to mark it.");
        else ImGui.TextDisabled("B  My bags      R  Retainer      Lock protects all copies of the item.");
    }

    private void Rows(IEnumerable<Stack> items, bool editable)
    {
        Slot? remove = null;
        if (ImGui.BeginChild(editable ? "marked" : "reviewed", Vector2.Zero, false))
        {
            foreach (var item in items)
            {
                ImGui.PushID(item.Location.Label);
                if (editable)
                {
                    if (ImGui.SmallButton("x")) remove = item.Location;
                    Hint("Unmark stack");
                    ImGui.SameLine();
                    bool locked = Rules.Locked.Contains(item.Key.Id);
                    if (ImGui.SmallButton(locked ? "Keep" : "Lock"))
                    {
                        if (locked) Rules.Locked.Remove(item.Key.Id);
                        else Rules.Locked.Add(item.Key.Id);
                        Save();
                    }
                    Hint(locked ? "Locked. Click to unlock this item type." : "Protect all copies of this item.");
                    ImGui.SameLine();
                }
                ImGui.TextColored(item.Location.IsRetainer ? Gold : Mint, item.Location.IsArmoury ? $"{item.Location.Label}  iLv {item.Item.Level}" :
                    editable ? (item.Location.IsRetainer ? "R" : "B") : item.Location.Label);
                ImGui.SameLine();
                if (item.Item.Unique)
                {
                    ImGui.TextColored(Gold, "[Unique]");
                    ImGui.SameLine();
                }
                ImGui.TextWrapped($"{item.Key.Count:N0} x {item.Name}");
                Hint($"ID {item.Key.Id}   |   {item.Location.Label}   |   {item.Item.Category}\n{item.Value:N0} base gil   |   Item level {item.Item.Level}");
                if (!editable) ImGui.TextDisabled($"ID {item.Key.Id}   /   {item.Value:N0} base gil");
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
        if (remove is {} key) selection.Marked.Remove(key);
    }

    private void Review(Batch plan)
    {
        bool loss = plan.Action is Operation.Discard or Operation.RetainerSale or Operation.VendorSale;
        ImGui.TextColored(loss ? Coral : Mint, Title(plan.Action));
        if (retainerName.Length > 0) { ImGui.SameLine(); ImGui.TextUnformatted(retainerName); }
        ImGui.Separator();
        Columns("review", () =>
        {
            ImGui.TextUnformatted($"{plan.Items.Length} stacks  /  {plan.Items.Sum(s => (long)s.Key.Count):N0} items");
            ImGui.TextDisabled(plan.Scope.Armoury ? "Armoury Chest / all marked tabs" : "B = my bag     R = retainer");
            ImGui.Separator();
            Rows(plan.Items, false);
        }, () =>
        {
            ImGui.TextColored(armed ? Coral : Gold, armed ? "LIVE ACTIONS" : "PREVIEW ONLY");
            if (plan.Action is Operation.VendorSale or Operation.RetainerSale)
                ImGui.TextWrapped($"{plan.Items.Sum(x => x.Value):N0} base gil. Final NPC prices may vary. No market listing.");
            if (plan.Action == Operation.Discard)
            {
                int unique = plan.Items.Count(x => x.Item.Unique);
                if (unique > 0) ImGui.TextColored(Coral, $"Unique stacks to discard: {unique}");
                ImGui.TextWrapped("You will lose whole stacks. There is no undo.");
            }
            if (blockedNote != null) ImGui.TextWrapped(blockedNote);
            if (armed)
            {
                ImGui.Checkbox("I checked all stacks", ref consent);
                ImGui.BeginDisabled(!consent);
                if (ActionButton($"Confirm {plan.Items.Length} stacks", loss)) Confirm();
                ImGui.EndDisabled();
            }
            else ImGui.TextWrapped("Go back and enable Live actions to apply.");
            if (ImGui.Button("Back", new Vector2(-1, 0))) { review = null; consent = false; note = ""; }
        }, 17.5f, 9);
    }

    private void Progress(Batch batch)
    {
        ImGui.TextColored(Mint, Title(batch.Action));
        ImGui.ProgressBar((float)batch.Done / batch.Items.Length, new Vector2(-1, 0), $"{batch.Done} / {batch.Items.Length}");
        if (!batch.Finished) ImGui.TextWrapped(batch.Items[batch.Done].Name);
        ImGui.TextWrapped("Keep both windows open. Check any game prompts. Stop cancels only remaining requests.");
        if (ImGui.Button("Stop queue", new Vector2(-1, 0))) Stop("Stopped. The current request may still complete.");
    }
}
