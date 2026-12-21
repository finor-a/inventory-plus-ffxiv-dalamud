using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Bounds = FFXIVClientStructs.FFXIV.Common.Math.Bounds;
using Item = Lumina.Excel.Sheets.Item;

namespace InventoryPlus;

internal readonly record struct Cell(Vector2 Min, Vector2 Max, int Icon)
{
    internal Vector2 Center => (Min + Max) / 2;
    internal bool Contains(Vector2 pos) => pos.X >= Min.X && pos.Y >= Min.Y && pos.X < Max.X && pos.Y < Max.Y;
}
internal sealed record Grid(bool Retainer, int Offset, Cell[] Cells, ushort Id);
internal sealed class Snapshot
{
    internal GearTab? Tab;
    internal bool VerifiedOrder;
    internal uint HomeWorld;
    internal string WorldName = "";
    internal readonly Dictionary<Slot, Stack> All = new();
    internal Stack?[] Bags = [], Retainer = [];
    internal Stack?[] Order(bool retainer) => retainer ? Retainer : Bags;
}

internal sealed unsafe class Game(IClientState client, IPlayerState player, ICondition conditions, IGameGui gui, IDataManager data)
{
    private readonly Dictionary<uint, Info> cache = new();
    public string RetainerName { get; private set; } = "";
    public Vector2 BagMin { get; private set; }
    public Vector2 BagMax { get; private set; }
    private ulong namedRetainer;
    private AtkUnitBase* Visible(string name)
    {
        var a = gui.GetAddonByName<AtkUnitBase>(name, 1);
        return a != null && a->IsReady && a->IsVisible && a->RootNode != null ? a : null;
    }
    private AtkUnitBase* PlayerWindow()
    {
        var a = Visible("InventoryExpansion");
        if (a == null) a = Visible("InventoryLarge");
        if (a == null) a = Visible("Inventory");
        return a;
    }
    private AtkUnitBase* RetainerWindow()
    {
        var a = Visible("InventoryRetainerLarge");
        return a == null ? Visible("InventoryRetainer") : a;
    }

    private static GearTab? CurrentTab(AtkUnitBase* board) =>
        board == null ? null : GearTab.At(((AddonArmouryBoard*)board)->TabIndex);

    public GearTab? CurrentTab() => CurrentTab(Visible("ArmouryBoard"));

    public bool TryScope(out Scope scope, out Vector2 position)
    {
        scope = default;
        position = default;
        if (!client.IsLoggedIn || gui.GameUiHidden || !player.IsLoaded || player.ContentId == 0 ||
            conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51] ||
            conditions[ConditionFlag.LoggingOut] || conditions[ConditionFlag.InCombat] ||
            conditions[ConditionFlag.WatchingCutscene] || conditions[ConditionFlag.OccupiedInCutSceneEvent])
            return false;
        var bag = PlayerWindow();
        var ret = RetainerWindow();
        var shop = Visible("Shop");
        var board = ret == null && shop == null ? Visible("ArmouryBoard") : null;
        if (board != null) bag = board;
        if (bag == null && ret == null) return false;
        var anchor = bag != null ? bag : ret;
        BagMin = new Vector2(anchor->X, anchor->Y);
        BagMax = BagMin + new Vector2(anchor->GetScaledWidth(true), anchor->GetScaledHeight(true));
        if (ret != null && bag != null)
        {
            var other = new Vector2(ret->X, ret->Y);
            BagMin = Vector2.Min(BagMin, other);
            BagMax = Vector2.Max(BagMax, other + new Vector2(ret->GetScaledWidth(true), ret->GetScaledHeight(true)));
        }
        position = new Vector2(anchor->X + anchor->GetScaledWidth(true) + 6, anchor->Y);
        ulong owner = 0;
        if (ret != null)
        {
            if (shop != null || !conditions[ConditionFlag.OccupiedSummoningBell]) return false;
            var manager = RetainerManager.Instance();
            var order = ItemOrderModule.Instance();
            var agent = AgentRetainer.Instance();
            if (manager == null || order == null || agent == null || !agent->IsAgentActive()) return false;
            var live = manager->GetActiveRetainer();
            if (live == null || live->RetainerId == 0 || live->RetainerId != order->ActiveRetainerId) return false;
            owner = live->RetainerId;
            if (owner != namedRetainer)
            {
                RetainerName = live->NameString;
                namedRetainer = owner;
            }
        }
        else if (conditions[ConditionFlag.OccupiedSummoningBell]) return false;
        scope = new Scope(player.ContentId, owner, client.TerritoryType, shop == null ? (ushort)0 : shop->Id,
            ret == null ? (ushort)0 : ret->Id, board == null ? (ushort)0 : board->Id);
        return true;
    }

    public bool Busy()
    {
        var stage = AtkStage.Instance();
        return stage == null || stage->DragDropManager.IsDragging ||
            Visible("SelectYesno") != null || Visible("InputNumeric") != null || Visible("ContextMenu") != null ||
            Visible("ContextSubMenu") != null || Visible("SelectOk") != null || Visible("RetainerSell") != null ||
            Visible("RetainerSellList") != null || Visible("Trade") != null || Visible("SalvageDialog") != null;
    }

    private Info? Lookup(uint id)
    {
        if (cache.TryGetValue(id, out var item)) return item;
        if (!data.GetExcelSheet<Item>().TryGetRow(id, out var row)) return null;
        string category = row.ItemUICategory.ValueNullable?.Name.ExtractText() ?? "";
        return cache[id] = new Info(row.Name.ExtractText(), category, row.Icon, row.PriceLow,
            row.EquipSlotCategory.RowId != 0, row.IsUnique, row.IsIndisposable, row.Rarity, row.LevelItem.RowId,
            !row.IsUntradable && row.ItemSearchCategory.RowId != 0);
    }

    private static InventoryContainer* Container(int id)
    {
        var m = InventoryManager.Instance();
        if (m == null) return null;
        var c = m->GetInventoryContainer((InventoryType)id);
        return c != null && c->IsLoaded && c->Type == (InventoryType)id && c->Items != null && c->Size > 0 && c->Size <= (GearTab.Find(id)?.Capacity ?? 35) ? c : null;
    }
    public (bool loaded, Stack? item) Read(Slot slot)
    {
        if (!slot.Supported) return (false, null);
        var bag = Container(slot.Container);
        if (bag == null || slot.Index >= bag->Size) return (false, null);
        return ReadItem(slot, bag->Items + slot.Index);
    }
    private (bool loaded, Stack? item) ReadItem(Slot slot, InventoryItem* raw)
    {
        if (raw->IsSymbolic) return (false, null);
        if (raw->ItemId == 0) return (true, null);
        if (raw->Quantity <= 0 || raw->Slot != slot.Index || (int)raw->Container != slot.Container) return (false, null);
        var meta = Lookup(raw->ItemId);
        if (meta == null) return (false, null);
        var m = raw->Materia;
        ulong grades = 0;
        foreach (var g in raw->MateriaGrades) grades = (grades << 8) | g;
        var key = new Fingerprint(slot, raw->ItemId, raw->Quantity, (byte)raw->Flags, raw->Condition,
            raw->SpiritbondOrCollectability, raw->CrafterContentId, raw->GlamourId,
            (ushort)(raw->Stains[0] | (raw->Stains[1] << 8)), m[0], m[1], m[2], m[3], m[4], grades);
        var gearsets = RaptureGearsetModule.Instance();
        bool inSet = meta.Gear && (gearsets == null || gearsets->IsItemRegisteredToGearset(raw, null, 14));
        return (true, new Stack(key, meta, inSet));
    }

    public Snapshot Scan(Scope scope, IEnumerable<Slot>? marked = null)
    {
        var world = player.HomeWorld;
        var s = new Snapshot { HomeWorld = world.RowId, WorldName = world.ValueNullable?.Name.ExtractText() ?? "" };
        var order = ItemOrderModule.Instance();
        if (scope.Armoury)
        {
            s.Tab = CurrentTab();
            // The grid and Add matches only see the active tab. Retain other
            // marks only if their original physical slots still match.
            if (marked != null)
                foreach (var slot in marked)
                    if (slot.IsArmoury && slot.Container != s.Tab?.Container && Read(slot).item is {} item)
                        s.All[slot] = item;
            if (s.Tab is {} tab)
            {
                var physical = Container(tab.Container);
                if (physical == null || physical->Size != tab.Capacity) return s;
                var items = new Stack?[tab.Capacity];
                for (int i = 0; i < items.Length; i++)
                {
                    var slot = new Slot(tab.Container, i);
                    var (loaded, gear) = ReadItem(slot, physical->Items + i);
                    if (!loaded) return s;
                    if (gear != null) s.All[slot] = items[i] = gear;
                }
                // A list remains usable when we cannot verify the display order.
                s.Bags = items;
                if (order == null) return s;
                var sorter = order->ArmourySorter[Array.IndexOf(GearTab.Tabs, tab)].Value;
                if (sorter == null || (int)sorter->InventoryType != tab.Container ||
                    sorter->Items.Count != items.Length || sorter->ItemsPerPage != items.Length ||
                    sorter->PercentComplete is > 0 and < 100) return s;
                Span<int> positions = stackalloc int[items.Length];
                for (int i = 0; i < positions.Length; i++)
                {
                    var entry = sorter->Items[i].Value;
                    if (entry == null || entry->Page != 0) return s;
                    positions[i] = entry->Slot;
                }
                if (GridMatch.GearOrder(items, positions) is not {} sorted) return s;
                s.Bags = sorted;
                s.VerifiedOrder = true;
            }
            return s;
        }
        if (order == null) return s;
        s.Bags = ScanBag(s, false, order->InventorySorter);
        if (scope.Retainer != 0 && order->ActiveRetainerId == scope.Retainer)
            s.Retainer = ScanBag(s, true, order->GetActiveRetainerSorter());
        return s;
    }

    private Stack?[] ScanBag(Snapshot snapshot, bool ret, ItemOrderModuleSorter* sorter)
    {
        int count = ret ? 175 : 140, first = ret ? 10000 : 0;
        var order = new Stack?[count];
        var slots = new List<Slot>(count);
        for (int p = 0; p < (ret ? 7 : 4) && slots.Count < count; p++)
        {
            var c = Container(first + p);
            if (c == null) return [];
            for (int i = 0; i < c->Size; i++)
            {
                var slot = new Slot(first + p, i);
                var (loaded, item) = ReadItem(slot, c->Items + i);
                if (!loaded) return [];
                slots.Add(slot);
                if (item != null) snapshot.All[slot] = item;
            }
        }
        if (slots.Count != count || sorter == null || sorter->Items.Count != count ||
            sorter->ItemsPerPage is not (25 or 35) || (sorter->PercentComplete > 0 && sorter->PercentComplete < 100))
            return [];
        Span<bool> used = stackalloc bool[count];
        used.Clear();
        for (int i = 0; i < count; i++)
        {
            var entry = sorter->Items[i].Value;
            if (entry == null || entry->Slot >= sorter->ItemsPerPage) return [];
            int physical = entry->Page * sorter->ItemsPerPage + entry->Slot;
            if (physical >= slots.Count || used[physical]) return [];
            used[physical] = true;
            order[i] = snapshot.All.GetValueOrDefault(slots[physical]);
        }
        return order;
    }

    public List<Grid> Grids(Snapshot snapshot, Scope scope)
    {
        var grids = new List<Grid>();
        if (scope.Armoury)
        {
            var addon = Visible("ArmouryBoard");
            if (addon == null || addon->Id != scope.ArmouryWindow || !snapshot.VerifiedOrder ||
                snapshot.Tab == null || CurrentTab(addon) != snapshot.Tab) return grids;
            var board = (AddonArmouryBoard*)addon;
            int count = snapshot.Bags.Length;
            if (count > board->Slots.Length) return grids;
            var slots = new Cell[count];
            for (int i = 0; i < count; i++)
            {
                var drag = board->Slots[i].Value;
                if (drag == null || ReadCell(drag) is not {} cell) return grids;
                slots[i] = cell;
            }
            if (GridMatch.FindPage(slots.Select(x => x.Icon).ToArray(), snapshot.Bags) == 0)
                grids.Add(new Grid(false, 0, slots, addon->Id));
            return grids;
        }
        var units = RaptureAtkUnitManager.Instance();
        if (units == null) return grids;
        ref var list = ref units->AllLoadedUnitsList;
        var entries = list.Entries;
        for (int i = 0; i < Math.Min((int)list.Count, entries.Length); i++)
        {
            var addon = entries[i].Value;
            if (addon == null || !addon->IsVisible || !addon->IsReady || addon->RootNode == null) continue;
            var name = addon->Name;
            bool ret = name.StartsWith("RetainerGrid"u8) || name.StartsWith("InventoryRetainer"u8);
            if (!ret && !name.StartsWith("InventoryGrid"u8)) continue;
            var order = snapshot.Order(ret);
            if (order.Length == 0) continue;
            var cells = ReadGrid(addon);
            if (cells.Length == 0) continue;
            int offset = GridMatch.FindPage(cells.Select(x => x.Icon).ToArray(), order);
            if (offset >= 0) grids.Add(new Grid(ret, offset, cells, addon->Id));
        }
        return grids;
    }

    private static Cell[] ReadGrid(AtkUnitBase* addon)
    {
        var cells = new List<Cell>(35);
        var nodes = addon->UldManager.NodeList;
        int n = addon->UldManager.NodeListCount;
        if (nodes == null || n is < 25 or > 2048) return [];
        for (int i = 0; i < n; i++)
        {
            var node = nodes[i];
            if (node == null || (int)node->Type < 1000 || !node->IsVisible()) continue;
            var drag = node->GetAsAtkComponentDragDrop();
            if (drag != null && ReadCell(drag) is {} cell) cells.Add(cell);
        }
        if (cells.Count is not (25 or 35)) return [];
        return cells.OrderBy(x => x.Min.Y).ThenBy(x => x.Min.X).ToArray();
    }

    private static Cell? ReadCell(AtkComponentDragDrop* drag)
    {
        var node = drag->OwnerNode;
        if (node == null || !node->IsVisible()) return null;
        Bounds rect = default;
        node->GetBounds(&rect);
        var min = new Vector2(rect.Pos1.X, rect.Pos1.Y);
        var max = new Vector2(rect.Pos2.X, rect.Pos2.Y);
        if (max.X - min.X is < 12 or > 180 || max.Y - min.Y is < 12 or > 180) return null;
        int icon = drag->AtkComponentIcon == null ? 0 : drag->GetIconId();
        return new Cell(min, max, icon);
    }

    public string? SwapStacks(Stack left, Stack right)
    {
        var a = left.Location;
        var b = right.Location;
        var inventory = InventoryManager.Instance();
        if (inventory == null || !a.Supported || !b.Supported || a.IsArmoury || b.IsArmoury || a == b || a.IsRetainer != b.IsRetainer ||
            left.Key.Id == right.Key.Id || Busy() || Read(a).item?.Key != left.Key || Read(b).item?.Key != right.Key)
            return "The two stacks could not be verified.";
        // The next step is gated by a fresh read of both visible positions, not the return code.
        _ = inventory->MoveItemSlot((InventoryType)a.Container, (ushort)a.Index,
            (InventoryType)b.Container, (ushort)b.Index, false);
        return null;
    }

    public void Sort(string[] commands)
    {
        var ui = UIModule.Instance();
        if (ui == null || Busy()) throw new InvalidOperationException("Close other menus before sorting.");
        foreach (var line in commands)
        {
            var text = new Utf8String(line);
            try { ui->ProcessChatBoxEntry(&text, 0, false); }
            finally { text.Dtor(); }
        }
    }

    public string? Send(Stack item, Operation action)
    {
        if (!item.Location.Supported || item.Location.IsArmoury && action != Operation.Discard)
            return "Invalid source.";
        var type = (InventoryType)item.Location.Container;
        int slot = item.Location.Index;
        if (action == Operation.Discard)
        {
            var m = InventoryManager.Instance();
            if (m == null) return "Inventory unavailable.";
            _ = m->DiscardItem(type, (ushort)slot);
            return null;
        }
        if (action == Operation.VendorSale) return Vendor(type, slot);
        var agent = AgentRetainer.Instance();
        if (agent == null || !agent->IsAgentActive() || RetainerWindow() == null) return "Retainer closed.";
        // FFXIVClientStructs InventoryContextEvent.HandleCallback, API 15.
        ulong command = action switch
        {
            Operation.Retrieve => 0UL,
            Operation.Entrust => 1UL,
            Operation.RetainerSale => 5UL,
            _ => throw new InvalidOperationException("Unknown action.")
        };
        agent->HandleCallback((uint)slot, type, 0, command);
        return null;
    }

    private string? Vendor(InventoryType type, int slot)
    {
        var shop = Visible("Shop");
        var bag = PlayerWindow();
        var ctx = AgentInventoryContext.Instance();
        if (shop == null || ctx == null || bag == null || Visible("ContextMenu") != null)
            return "Open a regular gil shop and your inventory.";
        var label = data.GetExcelSheet<Addon>().GetRow(93).Text.ExtractText();
        if (string.IsNullOrWhiteSpace(label)) return "Sell label unavailable.";
        ctx->OpenForItemSlot(type, slot, 0, bag->Id);
        var menu = gui.GetAddonByName<AtkUnitBase>("ContextMenu", 1);
        if (menu == null || ctx->TargetInventoryId != type || ctx->TargetInventorySlotId != slot ||
            ctx->ContextItemCount is < 1 or > 32 || ctx->ContexItemStartIndex < 0 ||
            ctx->ContexItemStartIndex + ctx->ContextItemCount > ctx->EventParams.Length)
            return "Could not verify the shop menu.";
        int target = -1;
        for (int i = 0; i < ctx->ContextItemCount; i++)
        {
            ref var entry = ref ctx->EventParams[ctx->ContexItemStartIndex + i];
            if (entry.Type is not (AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString) ||
                entry.String.ToString() != label) continue;
            if (target != -1 || ctx->IsContextItemDisabled(i)) return "Sell is unavailable.";
            target = i;
        }
        if (target == -1) return "No verified Sell entry. Check the shop.";
        // A plugin can change menu order. Require the displayed row to match too.
        int row = ctx->ContexItemStartIndex + target;
        if (menu->AtkValues == null || row >= menu->AtkValuesCount ||
            menu->AtkValues[row].Type is not (AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString) ||
            menu->AtkValues[row].String.ToString() != label) return "Shop menu was modified. Sale stopped.";
        AtkValue* args = stackalloc AtkValue[5];
        for (int i = 0; i < 5; i++) args[i] = new AtkValue { Type = AtkValueType.Int, Int = i == 1 ? target : 0 };
        menu->FireCallback(5, args, true);
        return null;
    }
}
