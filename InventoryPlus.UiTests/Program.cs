using System.Numerics;
using Dalamud.Bindings.ImGui;
using Newtonsoft.Json;
namespace InventoryPlus;
public partial class Plugin
{
#pragma warning disable CS8618
    private Plugin()
    {
        cfg = new Settings();
        scope = new Scope(5, 6, 8, 0, 7);
        var a = new Stack(new Fingerprint(new Slot(0, 5), 1, 1, 0), new Info("Copper Ore", "Stone", 123, 2, false, false, false, 1, 1));
        var b = new Stack(new Fingerprint(new Slot(10003, 1), 2, 1, 0), new Info("Willow Log", "Lumber", 124, 6, false, false, false, 1, 5));
        bags.Bags = new Stack?[140]; bags.Retainer = new Stack?[175];
        for(int i=0;i<16;i++) bags.Bags[i]=a with { Key = a.Key with { Slot = new Slot(0,i) } };
        bags.Retainer[1]=b; selection.Add([a,b]);
        retainerName = "Juniper";
        int[] sample = [105,87,10,5,4,29,24,94,5,1,1,1];
        string[] names = ["Fire Crystal","Iron Ore","Maple Log","Dodo Feather","Potion","Fire Shard","Flax","Cotton Boll","Rosewood Log","Mythril Ore","Rock Salt","Ash Log"];
        for(int i=0;i<sample.Length;i++)
        {
            var x = new Stack(new Fingerprint(new Slot(1,i), (uint)(100+i),sample[i],0), new Info(names[i],"Materials",123,3,false,false,false,1,1));
            bags.Bags[35+i] = x;
            if (i<5) selection.Add([x]);
        }
        for(int i=0;i<27;i++) bags.Bags[70+i]=a with { Key = a.Key with { Slot = new Slot(2,i), Count=i%4+1, Id=(uint)i+51 } };
        int[] last= [2, 1, 99, 1, 7, 3, 5, 6, 90, 91, 4, 1];
        for(int i=0;i<last.Length;i++) bags.Bags[105+i]=a with { Key = a.Key with { Slot = new Slot(3,i), Count=last[i], Id=(uint)i+351 } };
        mapped = retainerMapped = 1;
    }
#pragma warning restore CS8618
    public static void Main()
    {
        var p = new Plugin();
        p.cfg.Safety.Locked.Add(45);
        var oldSettings = JsonConvert.DeserializeObject<Settings>("""{"Safety":{"Locked":[45],"ProtectHq":false}}""")!;
        if (oldSettings.Safety.AllowUniqueDiscard || oldSettings.Safety.ProtectHq || !oldSettings.Safety.Locked.Contains(45))
            throw new Exception("Protection changed on upgrade");
        p.cfg.Safety.AllowUniqueDiscard = true;
        var saved=JsonConvert.SerializeObject(p.cfg);
        var restored=JsonConvert.DeserializeObject<Settings>(saved)!.Safety;
        if (!restored.Locked.Contains(45) || !restored.AllowUniqueDiscard) throw new Exception("Protection lost");
        p.cfg.Safety.AllowUniqueDiscard = false;
        Console.WriteLine("OK Settings upgrade and unique discard round trip");
        Console.WriteLine(ImGui.GetVersion());
        ImGui.CreateContext();
        var io = ImGui.GetIO();
        // Keep window size and position independent of earlier runs at other font sizes.
        unsafe { io.IniFilename = null; }
        io.DisplaySize = new Vector2(1920,1080);
        if (Environment.GetEnvironmentVariable("INVENTORYPLUS_TEST_FONT") == "Segoe")
        {
            unsafe { io.Fonts.AddFontFromFileTTF(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"segoeui.ttf"), 18, default, null); }
            var style=ImGui.GetStyle();
            style.FrameRounding=3;
            style.WindowRounding=6;
            style.ChildRounding=4;
            style.WindowPadding=new Vector2(12,10);
            style.FramePadding=new Vector2(7,4);
            style.ItemSpacing=new Vector2(9,6);
        }
        else io.Fonts.AddFontDefault();
        if (!io.Fonts.Build()) throw new Exception("Fonts");
        foreach(var mode in new[]{"Panel","Sort","Global","Protection","ProtectionOn","Review","Live","Discard","Progress","Sorting","Narrow","NarrowProtection"})
        for(int i=0;i<4;i++)
        {
            io.DeltaTime=1f/60;
            ImGui.NewFrame();
            float width=(mode.StartsWith("Narrow")?33:46)*ImGui.GetFontSize();
            ImGui.SetNextWindowPos(new Vector2(15,15));
            ImGui.SetNextWindowSizeConstraints(new Vector2(width,0), new Vector2(width,980));
            bool show=true;
            ImGui.Begin("InventoryPlus",ref show,ImGuiWindowFlags.AlwaysAutoResize|ImGuiWindowFlags.NoSavedSettings|ImGuiWindowFlags.NoCollapse);
            var batch=new Batch(p.scope,Operation.RetainerSale,p.selection.Marked.Values);
            p.Rules.AllowUniqueDiscard = mode is "ProtectionOn" or "Discard";
            if(mode is "Panel" or "Sort" or "Global" or "Protection" or "ProtectionOn" or "Narrow" or "NarrowProtection")
            {
                p.armed=mode=="Sort";
                p.section=mode switch { "Sort" or "Global"=>1, "Protection" or "ProtectionOn" or "NarrowProtection"=>2,_=>0 };
                p.layout=mode=="Global"?Layout.WholeInventory:Layout.EachBag;
                p.Panel();
            }
            else if(mode=="Discard")
            {
                var testScope = new Scope(5, 0, 8, 0, 0);
                var first = batch.Items[0];
                var unique = first with { Item = first.Item with { Name = "Amber Pendant", Unique = true } };
                p.armed=true;
                var oldName = p.retainerName;
                p.retainerName="";
                p.Review(new Batch(testScope, Operation.Discard, [unique, batch.Items[2]]));
                p.retainerName=oldName;
            }
            else if(mode=="Sorting")p.SortProgress(new BagRun(p.scope,false,p.PreviewPlan()!));
            else if(mode=="Progress")p.Progress(batch);
            else {p.armed=mode=="Live";p.Review(batch);}
            var size=ImGui.GetWindowSize();
            ImGui.End();
            ImGui.Render();
            if(i==3)
            {
                var count=ImGui.GetDrawData().TotalVtxCount;
                if(count<30 || size.Y < 25 || (!mode.StartsWith("Narrow") && size.X <= size.Y)) throw new Exception(mode);
                Console.WriteLine("OK " + mode + " " + size + " Vtx=" + count);
                Capture(mode,size);
            }
        }
        p.NavigationTest();
        p.InputCursorTest();
        p.OverlayTest();
        p.MarketWindowTest();
        p.ArmouryTest();
        p.prices.Dispose();
        ImGui.DestroyContext();
    }
    static partial void Capture(string mode,Vector2 size);
    private void ArmouryTest()
    {
        Reset();
        scope = new Scope(5, 0, 8, 0, 0, 33);
        bags.Tab = GearTab.At(10);
        bags.Bags = new Stack?[50];
        var ring = new Stack(new Fingerprint(new Slot(3300, 49), 10, 1, 0),
            new Info("Test ring", "Ring", 123, 80, true, false, false, 1, 725));
        bags.Bags[5] = ring;
        SelectMatching(bags.Bags);
        if (!selection.IsMarked(ring) || armed || cfg.GearPrimary != 2 || !cfg.GearDescending)
            throw new Exception("Armoury selection or defaults");
        for (int i = 0; i < 12; i++)
        {
            ImGui.NewFrame();
            ImGui.SetNextWindowSize(new Vector2(46*Unit, 17*Line));
            ImGui.Begin("Armoury test");
            section = i / 8;
            browseGear = i < 4;
            Panel();
            ImGui.End();
            ImGui.Render();
            if (i % 4 == 3 && ImGui.GetDrawData().TotalVtxCount < 100) throw new Exception("Armoury panel");
        }
        Console.WriteLine("OK Armoury browse, selection and sort panels");
    }

    private void MarketWindowTest()
    {
        bags.HomeWorld = 80;
        bags.WorldName = "Test world";
        scope = new Scope(5, 6, 8, 0, 7);
        bags.Bags = new Stack?[140];
        bags.Retainer = new Stack?[175];
        var item = new Info("Copper Ore", "Stone", 1, 2, false, false, false, 1, 1, true);
        for (int i = 0; i < 140; i++)
            bags.Bags[i] = new Stack(new Fingerprint(new Slot(i / 35, i % 35), 1, 3, 0), item);
        bags.Retainer[0] = new Stack(new Fingerprint(new Slot(10000, 0), 1, 2, 1), item);
        prices.Request(80, [], 0, false);
        ((Dictionary<uint, Quote>)prices.Prices)[1] = new Quote(10, 90, 0, Environment.TickCount64);
        OpenMarket();
        nextQuoteCheck = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            marketSource = i < 2 ? 0 : i == 2 ? 1 : 2;
            marketFilter = i == 4 ? "unmatched" : "";
            ImGui.NewFrame();
            DrawMarket();
            ImGui.Render();
            if (marketTotal != (i < 2 ? 4200 : i == 2 ? 180 : 4380) ||
                visibleRows.Length != (i < 2 ? 140 : i == 2 ? 1 : i == 3 ? 141 : 0) || prices.Busy)
                throw new Exception("Market window source, filter or totals");
        }
        MarketClickTest();
        CloseMarket();
        Console.WriteLine("OK Market window, bags, retainer, combined and filtered views");
    }
    private void MarketClickTest()
    {
        marketSource = 0;
        marketFilter = "";
        selection.Clear();
        open = armed = false;
        var io = ImGui.GetIO();
        var pos = new Vector2(30, 30);
        float u = ImGui.GetFontSize();
        void Frame(float x, bool down)
        {
            var point = pos + new Vector2(x, 24) * u;
            io.AddMousePosEvent(point.X, point.Y);
            io.AddMouseButtonEvent(0, down);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(pos);
            ImGui.SetNextWindowSize(new Vector2(47, 27) * u);
            DrawMarket();
            ImGui.Render();
        }
        void Click(float x)
        {
            Frame(x, false);
            Frame(x, true);
            Frame(x, false);
        }
        (bool, Stack?) ReadSlot(Slot slot) => (true, bags.Order(slot.IsRetainer)[slot.Container % 10000 * 35 + slot.Index]);
        Frame(3, false);
        Frame(3, false);
        Click(3);
        if (marketClick is not {} clicked) throw new Exception("Market name click");
        ApplyMarketClick(ReadSlot, false);
        if (!open || section != 0 || retainer || armed || selection.Marked.Count != 1 ||
            selection.Marked[clicked.Slot].Key != clicked)
            throw new Exception("Market click failed to mark one specific stack");
        Click(40);
        ApplyMarketClick(ReadSlot, false);
        if (selection.Marked.Count != 0) throw new Exception("Market price click did not unmark");
        Click(3);
        ApplyMarketClick(slot => (true, ReadSlot(slot).Item2! with { Key = clicked with { Count = 5 } }), false);
        if (selection.Marked.Count != 0 || marketWarning.Length == 0) throw new Exception("Stale market click");
        marketClick = bags.Retainer[0]!.Key;
        ApplyMarketClick(ReadSlot, false);
        if (!retainer || !selection.IsMarked(bags.Retainer[0]!)) throw new Exception("Retainer market mark");
        marketClick = clicked;
        ApplyMarketClick(ReadSlot, true);
        if (selection.Marked.Count != 1 || marketClick != null) throw new Exception("Busy market click");
        marketClick = clicked;
        review = new Batch(scope,Operation.RetainerSale,selection.Marked.Values);
        ApplyMarketClick(ReadSlot, false);
        review = null;
        if (selection.Marked.Count != 1 || marketClick != null) throw new Exception("Review market click");
        // A live inventory scan replaces the snapshot, invalidating the market view.
        bags = new Snapshot { HomeWorld = bags.HomeWorld, WorldName = bags.WorldName,
            Bags = [.. bags.Bags], Retainer = [.. bags.Retainer] };
        var first = bags.Bags[0]!;
        bags.Bags[0] = first with { Item = first.Item with { Marketable = false } };
        bags.Bags[1] = first with { Key = bags.Bags[1]!.Key with { Id = 999 } };
        marketSource = 0;
        Frame(3, false);
        if (visibleRows.Length != 138 || pricedCount != 138 || marketTotal != 4140 || visibleTotal != 4140)
            throw new Exception("Market list includes prohibited or unpriced stacks");
        marketFilter = "unmatched";
        Frame(3, false);
        if (visibleRows.Length != 0 || visibleTotal != 0 || marketTotal != 4140)
            throw new Exception("Search subtotal changed market estimate");
        marketFilter = "";
        var wall = new Stack(new Fingerprint(new Slot(0, 1), 2, 1, 0),
            new Info("Small Shirogane Castle Walls", "Exterior Wall", 123, 4812, false, false, false, 1, 1, true));
        var bound = wall with { Key = wall.Key with { Slot = new Slot(10000, 2), Bond = 1, Dye = 9 } };
        bags = new Snapshot { HomeWorld = 80, WorldName = "Test world", Bags = new Stack?[140], Retainer = new Stack?[175] };
        bags.Bags[1] = wall;
        bags.Retainer[2] = bound;
        ((Dictionary<uint, Quote>)prices.Prices)[2] = new Quote(1_069_995, null, 0, Environment.TickCount64);
        marketSource = 2;
        Frame(3, false);
        if (visibleRows.Length != 1 || pricedCount != 1 || marketTotal != 1_069_995 || MarketHint(bound) != "")
            throw new Exception("Bound wall received a cached price");
        if (visibleRows.Length != 1 || visibleRows[0].Stack != wall || visibleTotal != 1_069_995)
            throw new Exception("Wrong wall hidden");
        marketSource = 1;
        Frame(3, false);
        if (visibleRows.Length != 0 || pricedCount != 0 || marketTotal != 0)
            throw new Exception("Bound retainer wall still counted");
        Console.WriteLine("OK Bound housing items excluded from list, hover quote and totals");
        Console.WriteLine("OK Market clicks, duplicate stacks, retainer, stale and busy slots, review and priced stacks");
    }
    private void NavigationTest()
    {
        section=0;
        armed=false;
        layout=Layout.EachBag;
        float u=0;
        void Frame(float x,float y,bool down)
        {
            var io=ImGui.GetIO();
            io.AddMousePosEvent(x,y);
            io.AddMouseButtonEvent(0,down);
            ImGui.NewFrame();
            u=ImGui.GetFontSize();
            ImGui.SetNextWindowPos(new Vector2(30,30));
            ImGui.SetNextWindowSize(new Vector2(46*u,30*u));
            ImGui.Begin("Nav",ImGuiWindowFlags.NoTitleBar|ImGuiWindowFlags.NoSavedSettings);
            Panel();
            ImGui.End();
            ImGui.Render();
        }
        void Click(float pos)
        {
            float x=30+pos*u, y=30+1.4f*u;
            Frame(x,y,false); Frame(x,y,true); Frame(x,y,false);
        }
        Frame(0,0,false);Frame(0,0,false);
        Click(14);
        if(section!=1 || armed) throw new Exception("Sort tab");
        Click(35);
        if(!armed) throw new Exception("Live switch");
        Click(22);
        if(section!=2 || !armed) throw new Exception("Protection tab");
        Click(35);
        Click(5);
        if(section!=0 || armed) throw new Exception("Return to preview and selection");
        Console.WriteLine("OK Tabs and live actions switch");
    }
    private void InputCursorTest()
    {
        var io = ImGui.GetIO();
        bool textCursor = false;
        Vector2 search = default, gil = default;
        void Frame(Vector2 mouse, bool down = false, char key = '\0', bool externalInput = false)
        {
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, down);
            if (key != '\0') io.AddInputCharacter(key);
            ImGui.NewFrame();
            if (externalInput) ImGui.SetMouseCursor(ImGuiMouseCursor.TextInput);
            ImGui.SetNextWindowPos(new Vector2(30,30));
            ImGui.SetNextWindowSize(new Vector2(46*Unit,25*Unit));
            ImGui.Begin("InputTest",ImGuiWindowFlags.NoTitleBar|ImGuiWindowFlags.NoSavedSettings);
            var origin = ImGui.GetCursorScreenPos();
            var style = ImGui.GetStyle();
            var middle = ImGui.GetFrameHeight() * .5f;
            search = origin + new Vector2(16*Unit, middle);
            // Inside the protection child, past the heading, separator and three checkboxes.
            gil = origin + style.WindowPadding + new Vector2(2*Unit, Unit + 2*style.ItemSpacing.Y + 1 + 3*Line + middle);
            if (section == 0) SelectionPanel(); else SettingsPanel();
            ImGui.End();
            if (externalInput)
            {
                if (ImGui.GetMouseCursor() != ImGuiMouseCursor.TextInput)
                    throw new Exception("Cursor changed outside InventoryPlus");
            }
            else textCursor |= ImGui.GetMouseCursor() == ImGuiMouseCursor.TextInput;
            ImGui.Render();
        }
        void Focus(Vector2 at, string label)
        {
            textCursor = false;
            for (int i=0; i<10; i++) Frame(at);
            Frame(at, true);
            Frame(at);
            Frame(at);
            if (!io.WantTextInput) throw new Exception(label + " did not receive focus");
            if (textCursor) throw new Exception(label + " requested an I-beam cursor");
            Console.WriteLine("OK Stable hover and focus on " + label);
        }
        section = 0;
        Frame(Vector2.Zero);
        Focus(search, "filter");
        Frame(search, key:'a');
        Frame(search, key:'b');
        if (filter != "ab" || textCursor) throw new Exception("Filter typing or pointer");
        Frame(Vector2.Zero, externalInput:true);
        filter = "";
        section = 2;
        Frame(Vector2.Zero);
        Focus(gil, "gil cap");
        Frame(Vector2.Zero, true, externalInput:true);
        Frame(Vector2.Zero);
        Console.WriteLine("OK Filter text entry and cursor outside InventoryPlus");
        section = 0;
    }

    private void OverlayTest()
    {
        var first = bags.Bags.OfType<Stack>().First();
        selection.Clear();
        bags.Bags = new Stack?[140];
        var cells = new Cell[35];
        for(int i=0;i<35;i++)
        {
            var a = new Vector2(100+(i%5)*40,100+(i/5)*40);
            cells[i] = new Cell(a, a+new Vector2(38), 123);
            bags.Bags[i]=first with { Key = first.Key with { Slot = new Slot(0,i) } };
        }
        var grids = new List<Grid>{new(false,0,cells,1234)};
        void Frame(int x,int y,bool down,bool shift=false, bool keyA=false)
        {
            var io=ImGui.GetIO();
            io.AddMousePosEvent(x,y);
            io.AddMouseButtonEvent(0,down);
            io.AddKeyEvent(ImGuiKey.A,keyA);
            ImGui.NewFrame();
            PaintGrids(grids,!shift,shift);
            ImGui.Render();
        }
        void Expect(string what,int n)
        {
            if(selection.Marked.Count != n) throw new Exception(what+" expected "+n+", got "+selection.Marked.Count);
            Console.WriteLine("OK "+what+" -> "+n);
        }
        Frame(120,120,false); Frame(120,120,false); Frame(120,120,false);
        Frame(120,120,true); Frame(120,120,false);
        Expect("Ctrl+click",1);
        Frame(200,120,false,true); Frame(200,120,true,true); Frame(200,120,false,true);
        Expect("Shift+click",3);
        Frame(120,120,true); Frame(120,120,false);
        Expect("Unmark stack",2);
        selection.Clear();
        Frame(120,120,true); Frame(201,162,true); Frame(201,162,false);
        Expect("Box",6);
        Frame(201,162,false,false,true);
        Expect("Ctrl+A",35);
    }
}
