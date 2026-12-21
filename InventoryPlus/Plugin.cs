using System.Numerics;
using Dalamud.Configuration;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;

namespace InventoryPlus;

[Serializable]
internal sealed class Settings : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public Rules Safety { get; set; } = new();
    public bool ShowBadge { get; set; } = true;
    public int Primary { get; set; }
    public int Secondary { get; set; }
    public bool Descending { get; set; }
    public int BagSortKey { get; set; }
    public bool BagDescending { get; set; } = true;
    public int GearPrimary { get; set; } = 2;
    public int GearSecondary { get; set; }
    public bool GearDescending { get; set; } = true;
    public bool SplitAtGaps { get; set; }
}

public sealed partial class Plugin : IDalamudPlugin
{
    private const string Command = "/invplus";
    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly IContextMenu menus;
    private readonly IChatGui chat;
    private readonly Settings cfg;
    private readonly Game game;
    private readonly Selection selection = new();
    private Scope scope;
    private Snapshot bags = new();
    private Batch? active, review;
    private BagRun? arranging;
    private int retainerPageSize = 35;
    private int section;
    private Layout layout;
    private bool allGearTabs, browseGear;
    private bool open, markMode, armed, consent, retainer, fault;
    private string note = "", filter = "";
    private long nextScan, lastDraw, sortCooldown;
    private long previousDraw;
    private string retainerName = "";
    private (Scope scope, string[] commands, GearTab? tab)? sort;
    private Vector2 anchor;
    private string? blockedNote;
    private int mapped, retainerMapped;
    private Rules Rules => cfg.Safety;
    private bool Idle => active == null && review == null && sort == null && arranging == null;

    public Plugin(IDalamudPluginInterface pi, ICommandManager commands, IFramework framework,
        IPluginLog log, IClientState client, IPlayerState player, ICondition conditions, IGameGui gui,
        IDataManager data, IContextMenu menus, IChatGui chat)
    {
        this.pi = pi;
        this.commands = commands;
        this.framework = framework;
        this.log = log;
        this.menus = menus;
        this.chat = chat;
        cfg = pi.GetPluginConfig() as Settings ?? new Settings();
        cfg.Safety ??= new Rules();
        cfg.Safety.Locked ??= new();
        cfg.Primary = Math.Clamp(cfg.Primary, 0, SortPlan.Names.Length - 1);
        cfg.Secondary = Math.Clamp(cfg.Secondary, 0, SortPlan.Names.Length);
        cfg.GearPrimary = Math.Clamp(cfg.GearPrimary, 0, SortPlan.Names.Length - 1);
        cfg.GearSecondary = Math.Clamp(cfg.GearSecondary, 0, SortPlan.Names.Length);
        cfg.BagSortKey = Math.Clamp(cfg.BagSortKey, 0, BagPlan.Names.Length - 1);
        layout = cfg.SplitAtGaps ? Layout.SeparateBlocks : Layout.EachBag;
        game = new Game(client, player, conditions, gui, data);
        commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open InventoryPlus with your bags or Armoury Chest. /invplus market opens Universalis estimates. /invplus stop cancels pending actions."
        });
        framework.Update += Update;
        menus.OnMenuOpened += OnMenu;
        pi.UiBuilder.Draw += Draw;
        pi.UiBuilder.OpenMainUi += Show;
        pi.UiBuilder.OpenConfigUi += Show;
    }

    public void Dispose()
    {
        pi.UiBuilder.Draw -= Draw;
        pi.UiBuilder.OpenMainUi -= Show;
        pi.UiBuilder.OpenConfigUi -= Show;
        framework.Update -= Update;
        menus.OnMenuOpened -= OnMenu;
        commands.RemoveHandler(Command);
        Reset();
        prices.Dispose();
    }
    private void Save() => pi.SavePluginConfig(cfg);
    private void Show()
    {
        fault = false;
        if (!game.TryScope(out _, out _))
        {
            chat.Print("[InventoryPlus] Open your inventory, Armoury Chest or retainer inventory, then use /invplus.");
            return;
        }
        open = true;
        nextScan = 0;
    }
    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            Stop("Stopped. A request already sent may still complete.");
            armed = false;
        }
        else if (args.Trim().Equals("market", StringComparison.OrdinalIgnoreCase))
        {
            if (!game.TryScope(out var current, out _) || current.Armoury)
            { chat.Print("[InventoryPlus] Close the Armoury Chest and open your bags first."); return; }
            fault = false;
            OpenMarket();
        }
        else Show();
    }
    private void Stop(string reason)
    {
        note = active == null ? reason : $"{active.Done}/{active.Items.Length} complete. {reason}";
        if (arranging is {} run) note = $"{run.Done}/{run.Plan.Moves.Count} swaps. {reason}";
        if (active != null || arranging != null) chat.Print("[InventoryPlus] " + note);
        arranging = null;
        active = review = null;
        sort = null;
        drag = null;
        consent = false;
        marketClick = null;
        selection.Clear();
        nextScan = 0;
    }
    private void Reset()
    {
        if (active != null || arranging != null) Stop("Window or session changed. Check your last stack.");
        else Stop("");
        bags = new();
        CloseMarket();
        marketSource = marketSort = 0;
        marketFilter = "";
        scope = default;
        retainerName = "";
        retainerPageSize = 35;
        section = 0;
        layout = cfg.SplitAtGaps ? Layout.SeparateBlocks : Layout.EachBag;
        allGearTabs = browseGear = false;
        armed = markMode = retainer = open = false;
        filter = "";
        sortCooldown = 0;
    }
    private void Fail(Exception ex)
    {
        Reset();
        fault = true;
        log.Error(ex, "InventoryPlus paused");
        chat.Print("[InventoryPlus] Paused after an error. Check /xllog and use /invplus to reopen.");
    }
    private void Update(IFramework _)
    {
        if (fault) return;
        try
        {
            if (!game.TryScope(out var current, out anchor))
            {
                if (scope != default) Reset();
                return;
            }
            long now = Environment.TickCount64;
            if (current != scope)
            {
                if (scope != default) Reset();
                scope = current;
                if (scope.Retainer != 0) retainerName = game.RetainerName;
            }
            if (scope.Armoury && bags.Tab != game.CurrentTab())
            {
                nextScan = 0;
                drag = null;
                mapped = 0;
            }
            if (marketClick != null) ApplyMarketClick(game.Read, game.Busy());
            if ((active != null || sort != null || arranging != null) && now - lastDraw > 1000)
            {
                Stop("Window inactive. Check the last request.");
                return;
            }
            if (arranging is {} run)
            {
                if (!armed || !open) { Stop("Sort cancelled."); return; }
                if (previousDraw == lastDraw || now < run.NextRead) return;
                previousDraw = lastDraw;
                bags = game.Scan(scope);
                run.Tick(now, scope, bags.Order(run.Retainer), game.Busy(), game.SwapStacks);
                if (run.Finished)
                {
                    Stop(run.Error ?? (run.Plan.Skipped > 0 ? $"Finished. Unchanged groups: {run.Plan.Skipped}." : "Sorted within groups."));
                    sortCooldown = now + 300;
                }
                return;
            }
            if (sort is {} request)
            {
                sort = null;
                if (!armed || scope != request.scope || game.Busy() ||
                    (request.tab != null && request.tab != game.CurrentTab())) { note = "Sorting cancelled."; return; }
                selection.Clear();
                game.Sort(request.commands);
                sortCooldown = now + 1200;
                nextScan = 0;
                note = "Sort requested.";
            }
            if (active is {} batch)
            {
                if (lastDraw == previousDraw) return;
                previousDraw = lastDraw;
                batch.Tick(now, scope, Rules, game.Read, game.Busy(), game.Send);
                if (batch.Finished) Stop(batch.Error ?? "Finished.");
                return;
            }
            if (now >= nextScan && (open || marketOpen || selection.Marked.Count != 0 || needGrid))
            {
                bags = game.Scan(scope, selection.Marked.Keys);
                int before = selection.Marked.Count;
                selection.RemoveChanged(bags.All);
                if (selection.Marked.Count != before)
                {
                    note = "Changed stacks were unmarked. Check your selection.";
                    review = null;
                }
                nextScan = now + 250;
            }
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void OnMenu(IMenuOpenedArgs args)
    {
        if (fault || scope == default || !Idle || args.Target is not MenuTargetInventory menu ||
            menu.TargetItem is not {} item || item.IsEmpty) return;
        var slot = new Slot((int)item.ContainerType, (int)item.InventorySlot);
        if (!slot.Supported || slot.IsArmoury != scope.Armoury || slot.IsRetainer && scope.Retainer == 0 ||
            slot.IsArmoury && slot.Container != game.CurrentTab()?.Container) return;
        var (_, live) = game.Read(slot);
        if (live == null || live.Key.Id != item.BaseItemId || live.Key.Count != item.Quantity ||
            live.Key.Hq != item.IsHq) return;
        Scope source = scope;
        args.AddMenuItem(new MenuItem
        {
            Name = selection.IsMarked(live) ? "Unmark stack" : "Mark stack",
            OnClicked = _ =>
            {
                if (scope != source || !Idle || game.Read(slot).item?.Key != live.Key) return;
                selection.Toggle(live);
                open = true;
                section = 0;
                retainer = slot.IsRetainer;
                nextScan = 0;
            }
        });
        args.AddMenuItem(new MenuItem
        {
            Name = Rules.Locked.Contains(live.Key.Id) ? "Unlock item type" : "Lock item type",
            OnClicked = _ =>
            {
                if (scope != source || !Idle || game.Read(slot).item?.Key != live.Key) return;
                if (!Rules.Locked.Add(live.Key.Id)) Rules.Locked.Remove(live.Key.Id);
                Save();
            }
        });
    }

    private void Plan(Operation action)
    {
        if (!Idle || selection.Marked.Count == 0 || game.Busy()) { note = "Close other menus first."; return; }
        var entries = new List<Stack>();
        var reasons = new List<string>();
        foreach (var stack in selection.Marked.Values)
        {
            var current = game.Read(stack.Location).item;
            if (current == null || current.Key != stack.Key) { note = "Stack changed. Review again."; return; }
            if (Rules.Block(current, action, scope) is {} block) reasons.Add(block);
            else entries.Add(current);
        }
        blockedNote = reasons.Count == 0 ? null : $"{reasons.Count} excluded · " +
            string.Join(", ", reasons.GroupBy(x => x).Select(g => $"{g.Key} ({g.Count()})"));
        if (entries.Count == 0) { note = blockedNote ?? "Nothing selected."; return; }
        review = new Batch(scope, action, entries);
        markMode = consent = false;
        drag = null;
        note = "";
    }

    private void Confirm()
    {
        if (review is not {} plan || !consent || !armed || plan.Scope != scope || active != null) return;
        if (game.Busy()) { note = "Close other menus before confirming."; return; }
        foreach (var item in plan.Items)
        {
            var live = game.Read(item.Location).item;
            if (live == null || live.Key != item.Key || Rules.Block(live, plan.Action, scope) != null)
            { review = null; note = "A stack changed. Review again."; return; }
        }
        active = plan;
        review = null;
        consent = false;
    }
}
