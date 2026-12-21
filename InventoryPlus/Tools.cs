using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InventoryPlus;

public sealed partial class Plugin
{
    private static readonly string[] LayoutNames = ["Each bag", "Separate blocks", "All bags together"];
    private BagPlan? preview;
    private Snapshot? previewSource;
    private (bool ret, int size, Layout mode, int key, bool desc) previewArgs;

    private BagPlan? PreviewPlan()
    {
        int size = retainer ? retainerPageSize : 35;
        var order = bags.Order(retainer);
        if (order.Length == 0 || order.Length % size != 0) return null;
        var args = (retainer, size, layout, cfg.BagSortKey, cfg.BagDescending);
        if (previewSource != bags || previewArgs != args)
        {
            previewArgs = args;
            previewSource = bags;
            preview = new BagPlan(order, size, layout == Layout.SeparateBlocks, (BagKey)cfg.BagSortKey, cfg.BagDescending);
        }
        return preview;
    }

    private void SortControls()
    {
        int mode = (int)layout;
        ImGui.SetNextItemWidth(Unit * 14);
        if (ImGui.Combo("##layout", ref mode, LayoutNames, LayoutNames.Length))
        {
            layout = (Layout)mode;
            note = "";
            if (layout != Layout.WholeInventory) { cfg.SplitAtGaps = layout == Layout.SeparateBlocks; Save(); }
        }
        if (ImGui.GetWindowWidth() > 40 * Unit) ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Text, layout == Layout.WholeInventory ? Coral : Mint);
        ImGui.TextWrapped(layout switch
        {
            Layout.EachBag => "Keep bag boundaries and empty slots",
            Layout.SeparateBlocks => "Also split each bag at empty slots",
            _ => "Game sort may move items across bags"
        });
        ImGui.PopStyleColor();
        if (layout == Layout.WholeInventory) { GlobalControls(); return; }
        Columns("localSort", () =>
        {
            ImGui.TextColored(Mint, "SORT WITHIN GROUPS");
            ImGui.Separator();
            int key = cfg.BagSortKey;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##bagKey", ref key, BagPlan.Names, BagPlan.Names.Length))
            { cfg.BagSortKey = key; Save(); note = ""; }
            bool desc = cfg.BagDescending;
            if (ImGui.RadioButton("Descending", desc)) { cfg.BagDescending = true; Save(); note = ""; }
            ImGui.SameLine();
            if (ImGui.RadioButton("Ascending", !desc)) { cfg.BagDescending = false; Save(); note = ""; }
            ImGui.Spacing();
            var plan = PreviewPlan();
            bool canRun = plan != null && plan.Moves.Count > 0 && lastDraw >= sortCooldown && Idle;
            ImGui.BeginDisabled(!canRun || !armed);
            if (ActionButton(layout == Layout.EachBag ? "Sort each bag" : "Sort each block") && plan != null)
            {
                selection.Clear();
                markMode = false;
                drag = null;
                arranging = new BagRun(scope, retainer, plan);
                note = "";
            }
            ImGui.EndDisabled();
            if (!armed) ImGui.TextColored(Gold, "Enable Live actions to apply.");
            else if (plan != null && plan.Moves.Count == 0 && plan.Skipped == 0) ImGui.TextDisabled("Already sorted.");
            else if (plan != null) ImGui.TextDisabled($"{plan.Moves.Count} swaps. Marks will clear.");
        }, () =>
        {
            var plan = PreviewPlan();
            if (plan == null) { ImGui.TextWrapped("Waiting for the game to finish sorting."); return; }
            ImGui.TextColored(Mint, $"PREVIEW   /   {plan.Pages} BAGS");
            ImGui.Separator();
            for (int page = 0; page < plan.Pages; page++)
            {
                int start = page * plan.PageSize;
                var after = plan.Result.Skip(start).Take(plan.PageSize).OfType<Stack>().ToList();
                ImGui.TextColored(Gold, $"Bag {page + 1}");
                ImGui.SameLine(5 * Unit);
                if (after.Count == 0) { ImGui.TextDisabled("Empty"); continue; }
                string Describe(Stack s) => (BagKey)cfg.BagSortKey switch
                {
                    BagKey.Quantity => s.Key.Count.ToString(),
                    BagKey.Level => s.Item.Level.ToString(),
                    BagKey.Quality => s.Key.Hq ? "HQ" : "NQ",
                    BagKey.Category => s.Item.Category,
                    BagKey.Value => s.Value.ToString(),
                    BagKey.Id => s.Key.Id.ToString(),
                    _ => s.Name
                };
                bool shortLabel = cfg.BagSortKey is 0 or 2 or 5;
                int show = shortLabel ? 5 : 1;
                string sample = string.Join("  ", after.Take(show).Select(Describe));
                float reserved = after.Count > show ? ImGui.CalcTextSize("  ...").X : 0;
                while (show > 1 && ImGui.CalcTextSize(sample).X + reserved > ImGui.GetContentRegionAvail().X)
                {
                    show--;
                    sample = string.Join("  ", after.Take(show).Select(Describe));
                    reserved = ImGui.CalcTextSize("  ...").X;
                }
                ImGui.TextUnformatted(sample + (after.Count > show ? "  ..." : ""));
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.TextUnformatted($"Bag {page+1}   /   {after.Count} stacks");
                    for (int i = start; i < start + plan.PageSize; i++)
                        if (plan.Result[i] is {} entry) ImGui.TextUnformatted($"{i-start+1,2}.  {entry.Key.Count} x {entry.Name}");
                    ImGui.EndTooltip();
                }
            }
        }, 19.8f, retainer && retainerPageSize == 25 ? 8 : 6.1f);
        if (PreviewPlan() is { Skipped: > 0 } skipped)
            ImGui.TextColored(Gold, $"{skipped.Skipped} single-type groups left unchanged to prevent merging.");
        else ImGui.TextDisabled("Uses the current game order. Ties keep their order. Hover a preview row for the full bag.");
    }

    private void NativeSortOptions(bool gear)
    {
        ImGui.TextColored(Mint, gear ? "ARMOURY CHEST" : "GAME SORT");
        ImGui.Separator();
        int first = gear ? cfg.GearPrimary : cfg.Primary;
        int then = gear ? cfg.GearSecondary : cfg.Secondary;
        bool desc = gear ? cfg.GearDescending : cfg.Descending;
        ImGui.SetNextItemWidth(Unit * 13);
        bool edit = ImGui.Combo("First", ref first, SortPlan.Names, SortPlan.Names.Length);
        edit |= ImGui.Checkbox("Descending", ref desc);
        ImGui.SetNextItemWidth(Unit * 13);
        edit |= ImGui.Combo("Then (asc)", ref then, SecondaryNames, SecondaryNames.Length);
        if (!edit) return;
        if (gear) { cfg.GearPrimary = first; cfg.GearSecondary = then; cfg.GearDescending = desc; }
        else { cfg.Primary = first; cfg.Secondary = then; cfg.Descending = desc; }
        Save();
    }

    private void ArmourySort()
    {
        if (bags.Tab is not {} tab)
        {
            ImGui.TextWrapped("Open an equipment tab in the Armoury Chest. Soul crystals are excluded from selection.");
            return;
        }
        Columns("armourySort", () =>
        {
            NativeSortOptions(true);
        }, () =>
        {
            if (ImGui.RadioButton($"Current tab: {tab.Name}", !allGearTabs)) allGearTabs = false;
            if (ImGui.RadioButton("Entire Armoury Chest", allGearTabs)) allGearTabs = true;
            ImGui.BeginDisabled(!armed || !Idle || lastDraw < sortCooldown || bags.Bags.Length == 0);
            if (ActionButton(allGearTabs ? "Sort all tabs" : $"Sort {tab.Name}", true))
                sort = (scope, SortPlan.GearCommands(allGearTabs ? null : tab, cfg.GearPrimary,
                    cfg.GearDescending, cfg.GearSecondary - 1), tab);
            ImGui.EndDisabled();
            if (!armed) ImGui.TextColored(Gold, "Enable Live actions first.");
        }, 19.8f, 5.6f);
        ImGui.TextWrapped("Clears marks and replaces the game's /itemsort rules for the chosen target. Gear stays in its own tab.");
    }

    private void GlobalControls()
    {
        Columns("globalSort", () =>
        {
            NativeSortOptions(false);
        }, () =>
        {
            ImGui.TextColored(Coral, "ALL BAGS TOGETHER");
            ImGui.TextWrapped("Clears marks and replaces /itemsort rules. This may fill gaps and mix groups.");
            ImGui.BeginDisabled(!armed || !Idle || lastDraw < sortCooldown || bags.Order(retainer).Length == 0);
            if (ActionButton(retainer ? "Sort all retainer bags" : "Sort all my bags", true))
                sort = (scope, SortPlan.Commands(retainer, cfg.Primary, cfg.Descending, cfg.Secondary - 1), null);
            ImGui.EndDisabled();
            if (!armed) ImGui.TextColored(Gold, "Enable Live actions first.");
        }, 19.8f, 5.6f);
    }

    private void SortProgress(BagRun run)
    {
        ImGui.TextColored(Mint, run.Retainer ? "SORTING RETAINER BAGS" : "SORTING MY BAGS");
        if (!run.Finished)
        {
            int page = run.Plan.Moves[run.Done].From / run.Plan.PageSize + 1;
            ImGui.SameLine();
            ImGui.TextUnformatted($"Bag {page} of {run.Plan.Pages}");
        }
        ImGui.ProgressBar((float)run.Done / Math.Max(1, run.Plan.Moves.Count), new Vector2(-1, 0), $"{run.Done} / {run.Plan.Moves.Count} swaps");
        ImGui.TextWrapped("Keep your inventory open. Stopping leaves completed swaps in place.");
        if (ImGui.Button("Stop sorting", new Vector2(-1, 0))) Stop("Stopped. The current swap may still complete.");
    }

    private void SettingsPanel()
    {
        var rules = Rules;
        bool hq = rules.ProtectHq, gear = rules.ProtectEquipment, rare = rules.ProtectRare, badge = cfg.ShowBadge;
        bool allowUniqueDiscard = rules.AllowUniqueDiscard;
        int limit = rules.StackLimit;
        bool changed = false;
        Columns("protection", () =>
        {
            ImGui.TextColored(Mint, "PROTECT FROM SALES AND DISCARD");
            ImGui.Separator();
            changed |= ImGui.Checkbox("High quality (HQ)", ref hq);
            changed |= ImGui.Checkbox("Equipment", ref gear);
            changed |= ImGui.Checkbox("Uncommon and rare items", ref rare);
            ImGui.SetNextItemWidth(Unit * 11);
            changed |= ImGui.InputInt("Base gil cap", ref limit, 100, 1000);
            KeepInputPointerStable();
            Hint("Stack value at base NPC prices. Zero disables the cap. This does not check the Market Board.");
            ImGui.Separator();
            ImGui.PushStyleColor(ImGuiCol.Text, allowUniqueDiscard ? Coral : Gold);
            ImGui.PushStyleColor(ImGuiCol.CheckMark, Coral);
            changed |= ImGui.Checkbox("Allow discarding unique items", ref allowUniqueDiscard);
            ImGui.PopStyleColor(2);
            Hint("Only applies to Discard in your bags and Armoury Chest. All other protections still apply.\nUnique items cannot be sold through InventoryPlus.");
        }, () =>
        {
            ImGui.TextColored(Mint, "LOCKS & DISPLAY");
            ImGui.Separator();
            changed |= ImGui.Checkbox("Show Select + badge", ref badge);
            ImGui.TextUnformatted($"Locked item types: {rules.Locked.Count}");
            ImGui.TextWrapped("Right-click an item to change its lock. Locks prevent sale, discard and transfer. They allow sorting.");
        }, 19f, 6.4f);
        ImGui.TextWrapped("Unique items are always protected from sales. All other protections still apply to discard.");
        ImGui.TextWrapped("Gear set items, melded, dyed, glamoured and special items stay protected.");
        if (changed)
        {
            rules.ProtectHq = hq; rules.ProtectEquipment = gear; rules.ProtectRare = rare;
            rules.AllowUniqueDiscard = allowUniqueDiscard;
            rules.StackLimit = Math.Max(0, limit); cfg.ShowBadge = badge; Save();
        }
    }
}
