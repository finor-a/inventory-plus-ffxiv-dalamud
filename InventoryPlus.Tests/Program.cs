using InventoryPlus;
using Slot = InventoryPlus.Slot;
using Stack = InventoryPlus.Stack;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("FAIL: " + description);
    Console.WriteLine("OK  " + description);
    checks++;
}

var plain = new Scope(42, 0, 1, 0, 0);
var ret = new Scope(42, 7, 1, 0, 911);
var shop = plain with { Shop = 44 };
var a = new Stack(new Fingerprint(new Slot(0, 1), 1, 3, 0), new Info("Copper Ore", "Stone", 123, 2, false, false, false, 1, 1));
var b = new Stack(new Fingerprint(new Slot(1, 6), 2, 1, 0), new Info("Willow Log", "Lumber", 124, 6, false, false, false, 1, 5));
var c = a with { Key = a.Key with { Slot = new Slot(3, 20) } };
var r = b with { Key = b.Key with { Slot = new Slot(10006, 24) } };
var hq = a with { Key = a.Key with { Flags = 1 } };
var selection = new Selection();
Stack?[] grid = [b, null, a, c];
selection.Click(b, grid, false, "");
selection.Click(c, grid, true, "");
Check(selection.Marked.Count == 3 && selection.IsMarked(a), "range uses visible order and skips empty cells");
selection.Toggle(a);
Check(!selection.IsMarked(a) && selection.IsMarked(c), "same item in another slot is independent");
selection.Clear();
selection.Click(c, grid, false, "");
selection.Click(b, grid, true, "stone");
Check(selection.Marked.Count == 2 && !selection.IsMarked(b), "reverse range respects filter");
selection.RemoveChanged(new Dictionary<Slot, Stack> { [a.Location] = hq, [c.Location] = c });
Check(selection.Marked.Count == 1 && selection.IsMarked(c), "new quality invalidates selection");
Check(a.Matches("oRe") && a.Matches("1") && !a.Matches("999"), "item filter");
selection.Click(r, [r], true, "");
Check(selection.IsMarked(r) && selection.IsMarked(c), "ranges do not cross inventories");

var icons = new int[35];
icons[1] = 123;
var display = new Stack?[140];
display[36] = a;
Check(GridMatch.FindPage(icons, display) == 35, "page is matched by its contents after sorting");
display[71] = c;
Check(GridMatch.FindPage(icons, display) < 0, "reject indistinguishable pages");
display[71] = null;
icons[3] = 125;
Check(GridMatch.FindPage(icons, display) < 0, "reject mismatched extra icon");
Check(GridMatch.FindPage(new int[35], new Stack?[175]) < 0, "empty page is not actionable");
icons[3] = 0;
icons[1] = 1000123;
display[36] = hq;
Check(GridMatch.FindPage(icons, display) == 35, "HQ icon variant");
var retainer = new Stack?[175];
retainer[174] = r;
icons = new int[35];
icons[34] = 124;
Check(GridMatch.FindPage(icons, retainer) == 140, "last retainer item in five-page view");
var icons25 = new int[25];
icons25[24] = 124;
Check(GridMatch.FindPage(icons25, retainer) == 150, "last retainer item in seven-page view");
{
    var chest = plain with { ArmouryWindow = 501 };
    var safe = new Rules();
    var ring = b with { Key = b.Key with { Slot = new Slot(3300, 49), Count = 1 }, Item = b.Item with { Gear = true, Level = 725 } };
    var helm = ring with { Key = ring.Key with { Slot = new Slot(3201, 0) } };
    Check(GearTab.Tabs.Length == 11 && GearTab.At(-1) == null && GearTab.At(11) == null &&
        GearTab.Tabs.All(x => new Slot(x.Container, x.Capacity - 1).Supported && !new Slot(x.Container, x.Capacity).Supported),
        "Armoury boundaries including 50-slot weapons and rings");
    Check(new[] {1000, 3204, 3400, 32010}.All(x => !new Slot(x, 0).Supported) &&
        !new Slot(3201, -1).Supported && !new Slot(0, 35).Supported, "equipped, waist, crystals and invalid slots excluded");
    Check(safe.Block(ring, Operation.Discard, chest) == "Equipment", "Armoury preview starts protected");
    safe.ProtectEquipment = false;
    Check(safe.Block(ring, Operation.Discard, chest) == null && safe.Block(ring, Operation.Discard, plain) != null &&
        safe.Block(a, Operation.Discard, chest) != null, "Armoury and ordinary inventories stay isolated");
    Check(Enum.GetValues<Operation>().Where(op => op != Operation.Discard).All(op => safe.Block(ring, op, chest) != null)
        && safe.Block(ring, Operation.Discard, shop) != null && safe.Block(ring, Operation.Entrust, ret) != null,
        "Armoury never sells or transfers");
    Check(safe.Block(helm with { Gearset = true }, Operation.Discard, chest) == "Gear set" &&
        safe.Block(ring with { Key = ring.Key with { M2 = 4 } }, Operation.Discard, chest) == "Materia",
        "Armoury gear set and materia protections");
    var marks = new Selection();
    var physicalGear = new Stack?[50];
    physicalGear[49] = ring;
    var permutation = Enumerable.Range(0, 50).ToArray();
    (permutation[49], permutation[45]) = (permutation[45], permutation[49]);
    var ringGrid = GridMatch.GearOrder(physicalGear, permutation)!;
    Check(ringGrid[45] == ring && ringGrid[49] == null, "Armoury maps the final physical ring slot");
    permutation[49] = 49;
    Check(GridMatch.GearOrder(physicalGear, permutation) == null, "Armoury rejects duplicate slots");
    permutation[49] = 50;
    Check(GridMatch.GearOrder(physicalGear, permutation) == null &&
        GridMatch.GearOrder(physicalGear, permutation.AsSpan(1)) == null, "Armoury rejects out of bounds and partial orders");
    var ringIcons = new int[50];
    ringIcons[45] = (int)ring.Item.Icon;
    Check(GridMatch.FindPage(ringIcons, ringGrid) == 0, "Armoury matches display order independently of physical slot");
    marks.Click(ring, ringGrid, false, "");
    marks.Click(helm, [helm], true, "");
    Check(marks.Marked.Count == 2, "Armoury can mark multiple tabs");
    var discard = new Batch(chest, Operation.Discard, [ring, helm]);
    int gearCalls = 0;
    string? Record(Stack item, Operation op) { gearCalls++; return null; }
    discard.Tick(0, chest, safe, _ => (true, ring), false, Record);
    discard.Tick(1, chest, safe, _ => (true, null), false, Record);
    discard.Tick(600, chest, safe, _ => (true, helm with { Gearset = true }), false, Record);
    Check(discard.Done == 1 && gearCalls == 1 && discard.Error == "Gear set", "Armoury rechecks protections mid-batch");
    var closed = new Batch(chest, Operation.Discard, [helm]);
    closed.Tick(0, plain, safe, _ => (true, helm), false, Record);
    Check(closed.Error != null && gearCalls == 1, "closing Armoury cancels discard");
    Check(SortPlan.GearCommands(GearTab.At(1), 2, true, 4).SequenceEqual(["/itemsort clear head",
        "/itemsort condition head ilv des", "/itemsort condition head lv asc", "/itemsort execute head"]),
        "Armoury native item level sort for one tab");
    Check(SortPlan.GearCommands(null, 2, false, -1).SequenceEqual(["/itemsort clear armoury",
        "/itemsort condition armoury ilv asc", "/itemsort execute armoury"]), "Armoury whole chest native sort");
}

var rules = new Rules();
bool Block(Stack s, Operation action, Scope scope) => rules.Block(s, action, scope) != null;
Check(!Block(a, Operation.Discard, plain), "ordinary item eligible");
Check(Block(r, Operation.Discard, ret) && Block(r, Operation.Discard, plain), "no remote discard");
Check(!Block(r, Operation.RetainerSale, ret) && !Block(a, Operation.RetainerSale, ret), "retainer sale supports both sides");
Check(Block(r, Operation.RetainerSale, plain) && Block(a, Operation.RetainerSale, shop), "no retainer sale at a shop or away from bell");
Check(Block(r, Operation.Entrust, ret) && !Block(a, Operation.Entrust, ret), "entrust direction");
Check(Block(a, Operation.Retrieve, ret) && !Block(r, Operation.Retrieve, ret), "retrieve direction");
Check(!Block(a, Operation.VendorSale, shop) && Block(r, Operation.VendorSale, shop), "vendor has access to player items only");
Check(Block(a, Operation.Discard, shop) && Block(a, Operation.Discard, ret), "no discard in shops or at retainer");
Check(Block(hq, Operation.Discard, plain) && !Block(hq, Operation.Entrust, ret), "HQ loss prevention permits transfer");
Check(Block(a with { Key = a.Key with { Slot = new Slot(4, 1) } }, Operation.Discard, plain), "unknown bag is not actionable");
Check(Block(a with { Key = a.Key with { M4 = 1 } }, Operation.RetainerSale, ret), "last materia slot checked");
Check(Block(a with { Key = a.Key with { Flags = 8 } }, Operation.Discard, plain), "collectables");
Check(Block(a with { Key = a.Key with { Glamour = 123 } }, Operation.Discard, plain), "glamour");
Check(Block(a with { Key = a.Key with { Dye = 256 } }, Operation.Discard, plain), "second dye");
Check(Block(a with { Gearset = true }, Operation.Discard, plain), "gear set");
var unique = a with { Key = a.Key with { Count = 1 }, Item = a.Item with { Unique = true } };
var uniqueRetainer = r with { Item = r.Item with { Unique = true } };
Check(rules.Block(unique, Operation.Discard, plain) == "Unique", "unique discard is opt-in");
Check(rules.Block(unique, Operation.RetainerSale, ret) == "Unique", "unique sale blocked by default");
rules.AllowUniqueDiscard = true;
Check(!Block(unique, Operation.Discard, plain), "unique discard enabled in player bags");
Check(rules.Block(unique, Operation.VendorSale, shop) == "Unique" &&
      rules.Block(unique, Operation.RetainerSale, ret) == "Unique" &&
      rules.Block(uniqueRetainer, Operation.RetainerSale, ret) == "Unique", "unique discard never enables sales");
Check(!Block(unique, Operation.Entrust, ret) && !Block(uniqueRetainer, Operation.Retrieve, ret), "unique transfers unchanged");
Check(Block(uniqueRetainer, Operation.Discard, plain) && Block(uniqueRetainer, Operation.Discard, ret) &&
      Block(unique, Operation.Discard, shop) && Block(unique, Operation.Discard, ret), "unique discard respects inventory context");
Check(rules.Block(unique with { Item = unique.Item with { Indisposable = true } }, Operation.Discard, plain) == "Indisposable",
      "indisposable always takes precedence");
Check(rules.Block(unique with { Item = unique.Item with { Rarity = 2 } }, Operation.Discard, plain) == "Rare" &&
      rules.Block(unique with { Item = unique.Item with { Gear = true } }, Operation.Discard, plain) == "Equipment" &&
      rules.Block(unique with { Key = unique.Key with { Flags = 1 } }, Operation.Discard, plain) == "HQ",
      "unique discard still respects adjustable protections");
Check(Block(unique with { Gearset = true }, Operation.Discard, plain) &&
      Block(unique with { Key = unique.Key with { M0 = 5 } }, Operation.Discard, plain) &&
      Block(unique with { Key = unique.Key with { Dye = 1 } }, Operation.Discard, plain) &&
      Block(unique with { Key = unique.Key with { Glamour = 1 } }, Operation.Discard, plain) &&
      Block(unique with { Key = unique.Key with { Flags = 8 } }, Operation.Discard, plain), "unique discard respects fixed protections");
rules.Locked.Add(unique.Key.Id);
Check(rules.Block(unique, Operation.Discard, plain) == "Locked", "lock overrides unique discard");
rules.Locked.Clear();
Check(rules.Block(unique with { Item = unique.Item with { Price = 10000 } }, Operation.Discard, plain) == "Gil limit",
      "unique discard respects value limit");
var uniqueBatch = new Batch(plain, Operation.Discard, [unique]);
rules.AllowUniqueDiscard = false;
uniqueBatch.Tick(1, plain, rules, _ => (true, unique), false, (_, _) => throw new Exception("Unexpected discard"));
Check(uniqueBatch.Error == "Unique", "revoked unique permission is rechecked just before dispatch");
var enabledBatch = new Batch(plain, Operation.Discard, [unique]);
int uniqueRequests = 0;
enabledBatch.Tick(1, plain, new Rules { AllowUniqueDiscard = true }, _ => (true, unique), false,
    (s, op) => { if (s == unique && op == Operation.Discard) uniqueRequests++; return null; });
Check(enabledBatch.Waiting && uniqueRequests == 1, "eligible unique discard sends one request");
Check(Block(a with { Item = a.Item with { Indisposable = true } }, Operation.Discard, plain), "indisposable");
Check(Block(a with { Item = a.Item with { Price = 0 } }, Operation.RetainerSale, ret), "unsellable");
rules.StackLimit = 6;
Check(Block(a, Operation.Discard, plain), "gil cap is inclusive and covers stack total");
rules.StackLimit = 0;
rules.Locked.Add(1);
Check(Block(a, Operation.RetainerSale, ret) && Block(a, Operation.Entrust, ret), "lock applies to sale and transfer");
rules.Locked.Clear();

var state = new Dictionary<Slot, Stack> { [a.Location] = a, [r.Location] = r };
var requests = new List<Stack>();
(bool, Stack?) Read(Slot s) => (true, state.GetValueOrDefault(s));
string? Send(Stack s, Operation op) { requests.Add(s); return null; }
var q = new Batch(ret, Operation.RetainerSale, [a, r]);
q.Tick(0, ret, rules, Read, false, Send);
q.Tick(1000, ret, rules, Read, true, Send);
Check(q.Waiting && requests.Count == 1 && q.Done == 0, "never click confirmation or duplicate a pending request");
state.Remove(a.Location);
q.Tick(1200, ret, rules, Read, false, Send);
q.Tick(1400, ret, rules, Read, false, Send);
Check(q.Done == 1 && requests.Count == 1, "next request waits for the source to clear and a cooldown");
q.Tick(1800, ret, rules, Read, false, Send);
state.Remove(r.Location);
q.Tick(2200, ret, rules, Read, false, Send);
Check(q.Finished && q.Error == null && q.Done == 2 && requests.SequenceEqual([a, r]), "mixed retainer batch sends each slot once");
state[a.Location] = a;
requests.Clear();
var switched = new Batch(ret, Operation.RetainerSale, [a]);
switched.Tick(1, ret with { Retainer = 8 }, rules, Read, false, Send);
Check(switched.Error != null && requests.Count == 0, "retainer switch stops immediately");
foreach (var changed in new[] { hq, a with { Key = a.Key with { Count = 2 } }, a with { Key = a.Key with { Id = 99 } }, a with { Key = a.Key with { Crafter = 12 } } })
{
    var changedBatch = new Batch(plain, Operation.Discard, [a]);
    changedBatch.Tick(1, plain, rules, _ => (true, changed), false, Send);
    Check(changedBatch.Error != null && requests.Count == 0, "changed fingerprint stops before discard");
}
var missing = new Batch(plain, Operation.Discard, [a]);
missing.Tick(0, plain, rules, Read, false, Send);
missing.Tick(10, plain, rules, _ => (false, null), false, Send);
Check(missing.Error != null && missing.Done == 0, "unloaded bag is not success");
var timeout = new Batch(plain, Operation.Discard, [a]);
timeout.Tick(0, plain, rules, Read, false, Send);
timeout.Tick(15000, plain, rules, Read, false, Send);
timeout.Tick(45000, plain, rules, Read, false, Send);
Check(timeout.Error != null && requests.Count == 2, "timeout without retry");
var locked = new Batch(plain, Operation.Discard, [a]);
rules.Locked.Add(1);
locked.Tick(0, plain, rules, Read, false, Send);
Check(locked.Error == "Locked" && requests.Count == 2, "revalidate protection at dispatch");
rules.Locked.Clear();
var busy = new Batch(plain, Operation.Discard, [a]);
busy.Tick(0, plain, rules, Read, true, Send);
Check(busy.Error != null && requests.Count == 2, "foreign prompts stop dispatch");
bool refused = false;
try { _ = new Batch(plain, Operation.Discard, [a,a]); }
catch (ArgumentException) { refused = true; }
Check(refused, "duplicate slots refused");
Check(SortPlan.Commands(true, 1, true, 0).SequenceEqual(["/itemsort clear retainer", "/itemsort condition retainer stack des", "/itemsort condition retainer category asc", "/itemsort execute retainer"]), "native two-key sort");
Check(SortPlan.Commands(false, 0, false, 0).Length == 3, "sort ignores duplicate secondary");
Stack Sample(int pos, int count, int id, bool isRetainer = false)
{
    var slot = isRetainer ? new Slot(10000 + pos / 25, pos % 25) : new Slot(pos / 35, pos % 35);
    return new Stack(new Fingerprint(slot, (uint)id, count, 0), new Info("Item " + id, "Group " + (id % 4), (uint)id, (uint)(id * 2), false, false, false, 1, (uint)(id % 50)));
}
var pictured = new Stack?[140];
for (int i = 0; i < 16; i++) pictured[i] = Sample(i, 1, i + 1);
int[] quantities = [105,87,10,5,4,29,24,94,5,1,1,1];
for (int i = 0; i < quantities.Length; i++) pictured[35+i] = Sample(35+i, quantities[i], 100+i);
pictured[70] = Sample(70, 2, 200);
pictured[72] = Sample(72, 90, 201);
pictured[105] = Sample(105, 11, 300);
pictured[106] = Sample(106, 19, 301);
var byBag = new BagPlan(pictured, 35, false, BagKey.Quantity, true);
Check(byBag.Result.Take(35).SequenceEqual(pictured.Take(35)), "singletons retain the game gear order");
Check(byBag.Result.Skip(35).Take(5).Select(x=>x!.Key.Count).SequenceEqual([105,94,87,29,24]), "example stacks sorted within the second bag");
Check(byBag.Result[70]!.Key.Count == 90 && byBag.Result[71] == null && byBag.Result[72]!.Key.Count == 2, "gaps stay empty at their original indices");
Check(byBag.Result[105]!.Key.Count == 19 && byBag.Moves.All(x=>x.From/35==x.To/35), "no requests across display pages");
Check(new BagPlan(pictured,35,true,BagKey.Quantity,true).Result[70]!.Key.Count==2, "separate blocks stop at the first gap");
Check(new BagPlan(byBag.Result,35,false,BagKey.Quantity,true).Moves.Count==0, "sorted layout is idempotent");
var duplicates = new Stack?[140];
duplicates[0] = Sample(0, 5, 1);
duplicates[1] = Sample(1, 25, 1);
var noPivot = new BagPlan(duplicates,35,false,BagKey.Quantity,true);
Check(noPivot.Moves.Count == 0 && noPivot.Skipped == 1, "no merge when only duplicate stacks exist");
duplicates[2] = Sample(2, 1, 2);
var pivot = new BagPlan(duplicates,35,false,BagKey.Quantity,true);
Check(pivot.Moves.Count==3 && pivot.Result[2] == duplicates[2] && pivot.Result[0]!.Key.Count==25, "same-item swap uses a restored third stack");

bool Simulate(BagPlan plan, bool physical, bool forRetainer)
{
    var live = plan.Original.ToArray();
    var session = forRetainer ? ret : plain;
    var run = new BagRun(session, forRetainer, plan);
    int calls=0;
    for (long time=0; time<500000 && !run.Finished; time+=300)
    {
        run.Tick(time,session,live,false,(one,two) =>
        {
            int src=Array.IndexOf(live,one), dst=Array.IndexOf(live,two);
            if (src<0 || dst<0 || src/plan.PageSize!=dst/plan.PageSize || one.Key.Id==two.Key.Id)
                throw new Exception("Invalid swap");
            live[src] = physical ? two with { Key = two.Key with { Slot = one.Location } } : two;
            live[dst] = physical ? one with { Key = one.Key with { Slot = two.Location } } : one;
            calls++;
            return null;
        });
    }
    return run.Finished && run.Error==null && calls==plan.Moves.Count &&
        live.Select((x,i) => x==null ? plan.Result[i]==null : plan.Result[i]?.Key == (x.Key with { Slot = plan.Result[i]!.Location })).All(x=>x);
}
Check(Simulate(pivot,true,false) && Simulate(pivot,false,false), "third stack restored under either native swap representation");
Check(Simulate(byBag,true,false) && Simulate(byBag,false,false), "every swap checked before the next dispatch");
var sideEffect = new BagRun(plain,false,byBag);
int calls = 0;
string? CountSwap(Stack one,Stack two) { calls++; return null; }
sideEffect.Tick(0,plain,pictured,false,CountSwap);
sideEffect.Tick(250,plain,pictured,false,CountSwap);
sideEffect.Tick(500,plain,pictured,false,CountSwap);
sideEffect.Tick(4300,plain,pictured,false,CountSwap);
Check(calls==1 && sideEffect.Error!=null, "timeout is terminal without another request");
var change = new BagRun(plain,false,byBag);
change.Tick(0,plain,pictured,false,CountSwap);
var replaced=pictured.ToArray();
replaced[100]=Sample(100,77,500);
change.Tick(250,plain,replaced,false,CountSwap);
Check(calls==1 && change.Error!=null, "revalidate other pages before first request");
var moved = new BagRun(plain,false,byBag);
moved.Tick(0,ret,pictured,false,CountSwap);
Check(calls==1 && moved.Error!=null, "session change blocks sort");
var dialog = new BagRun(plain,false,byBag);
dialog.Tick(0,plain,pictured,true,CountSwap);
Check(calls==1 && dialog.Error!=null, "dialog blocks grouped sort");
var random = new Random(7331);
for (int trial=0; trial<300; trial++)
{
    bool rr=trial%3!=0;
    int size=trial%3==2 ? 25 : 35;
    var sample=new Stack?[rr?175:140];
    bool gaps=trial%2==0, descending=trial%5>1;
    for(int i=0;i<sample.Length;i++)
        if(random.Next(5)!=0) sample[i]=Sample(i,random.Next(1,100),random.Next(1,18),rr);
    var sorted=new BagPlan(sample,size,gaps,BagKey.Quantity,descending);
    for(int start=0;start<sample.Length;start+=size)
    {
        var oldPage=sample.Skip(start).Take(size).ToArray();
        var newPage=sorted.Result.Skip(start).Take(size).ToArray();
        if (!oldPage.Select(x=>x==null).SequenceEqual(newPage.Select(x=>x==null))) throw new Exception("Moved a gap");
        if (!oldPage.OfType<Stack>().ToHashSet().SetEquals(newPage.OfType<Stack>())) throw new Exception("Crossed page boundary");
        var groups=Enumerable.Range(0,size).Where(i=>oldPage[i]!=null).GroupBy(i=>gaps?oldPage.Take(i).Count(x=>x==null):0);
        foreach (var group in groups)
        {
            var oldItems=group.Select(i=>oldPage[i]!).ToList();
            var goal=oldItems.Select(x=>x.Key.Id).Distinct().Count()<2 ? oldItems :
                oldItems.OrderBy(x=>descending ? -x.Key.Count : x.Key.Count).ToList();
            if (!goal.SequenceEqual(group.Select(i=>newPage[i]))) throw new Exception("Incorrect or unstable sort");
        }
    }
    if (!Simulate(sorted,trial%4>=2,rr)) throw new Exception("Sort run failed");
}
Check(true, "300 seeded random layouts, both directions, gap modes, player and retainer page widths");
var marketItem = a with { Item = a.Item with { Marketable = true } };
var high = hq with { Item = marketItem.Item };
var quoteJson = """
{"results":[
  {"itemId":1,"nq":{"minListing":{"world":{"price":60,"worldId":null},"dc":{"price":1}}},
   "hq":{"minListing":{"world":{"price":100}}},"worldUploadTimes":[{"worldId":80,"timestamp":1234567890000}]},
  {"itemId":2,"nq":{"minListing":{"world":null,"region":{"price":8}}},"hq":{"minListing":{"world":{"price":0}}}},
  {"itemId":3,"nq":{"minListing":{"world":{"price":123,"worldId":4}}}},
  {"itemId":4}],"failedItems":[5]}
"""u8.ToArray();
var book = MarketClient.Parse(quoteJson, [1,2,3,5], 80, 1000);
var normal = MarketRow.Evaluate(marketItem, book) ?? throw new Exception("Missing NQ");
var premium = MarketRow.Evaluate(high, book) ?? throw new Exception("Missing HQ");
Check(normal.Unit == 60 && normal.Total == 180 && premium.Total == 300, "Home NQ and HQ listing prices");
Check(normal.Uploaded == 1234567890000 && book.Count == 3 && !book.ContainsKey(5), "Requested IDs and upload timestamp");
Check(book[2].Nq == null && book[2].Hq == null && book[3].Nq == null, "Reject zero and other world or region prices");
Check(MarketRow.Evaluate(a, book) == null && !MarketRow.Eligible(marketItem with { Key = a.Key with { Flags = 8 } }),
    "Unmarketable and collectable items excluded");
Check(!MarketRow.Eligible(marketItem with { Item = marketItem.Item with { Gear = true }, Key = a.Key with { Bond = 1 } }),
    "Used bound equipment excluded");
var wall = new Stack(new Fingerprint(new Slot(0, 3), 1, 1, 0),
    new Info("Small Shirogane Castle Walls", "Exterior Wall", 123, 4812, false, false, false, 1, 1, true));
var usedWall = wall with { Key = wall.Key with { Slot = new Slot(10000, 4), Bond = 1, Dye = 9 } };
var wallPrices = new Dictionary<uint, Quote> { [1] = new(1_069_995, null, 0, 0) };
var freshRow = MarketRow.Evaluate(wall, wallPrices);
var boundRow = MarketRow.Evaluate(usedWall, wallPrices);
Check(freshRow?.Total == 1_069_995 && boundRow == null &&
      usedWall.Value == 4812, "Cached quote values only the unbound wall and leaves NPC value unchanged");
Check(MarketRow.Priced([usedWall, wall], wallPrices).Single().Stack == wall,
      "Only the unbound copy appears in the list");
Check(!MarketRow.Eligible(usedWall with { Key = usedWall.Key with { Dye = 0 } }) &&
      MarketRow.Eligible(wall with { Key = wall.Key with { Dye = 9 } }),
      "Housing eligibility depends on binding independently of dye");
var big = normal with { Unit = 999_999_999 };
Check(big.Total == 2_999_999_997L, "64-bit stack totals");
var single = premium with { Stack = high with { Key = high.Key with { Count = 1 } } };
var noListing = marketItem with { Key = marketItem.Key with { Id = 2 } };
var noData = marketItem with { Key = marketItem.Key with { Id = 5 } };
Check(MarketRow.Priced([a, marketItem, noListing, noData, high], book).SequenceEqual([normal, premium]),
    "Market view excludes prohibited, missing and unlisted items");
var nqOnly = new Dictionary<uint, Quote> { [1] = new(111, 0, 0, 0) };
Check(MarketRow.Priced([marketItem, high], nqOnly).Single().Unit == 111,
    "No zero prices or NQ fallback for an unpriced HQ stack");
Check(!MarketRow.Priced([marketItem, high], new Dictionary<uint, Quote>()).Any(),
    "Empty price cache returns no rows");
MarketRow[] toSort = [single, normal];
Check(MarketRow.Sort(toSort, 0).SequenceEqual([normal,single]) &&
      MarketRow.Sort(toSort, 1).SequenceEqual([single,normal]), "Unit and stack sort differ");
Check(MarketRow.Sort(toSort, 2).SequenceEqual([single,normal]) &&
      MarketRow.Sort(toSort, 3).SequenceEqual([normal,single]), "Ascending sort by price");
var fixture = new PriceHandler();
using (var market = new MarketClient(fixture))
{
    var stacks = Enumerable.Range(1, 201).Select(i => marketItem with { Key = a.Key with { Id = (uint)i } })
        .Append(high).Append(a with { Key = a.Key with { Id = 303 } })
        .Append(usedWall with { Key = usedWall.Key with { Id = 304 } }).ToArray();
    void FinishPrices()
    {
        if (!SpinWait.SpinUntil(() => { market.Poll(Environment.TickCount64); return !market.Busy; }, 5000))
            throw new Exception("Test price request timed out");
    }
    market.Request(80, stacks, Environment.TickCount64, false);
    FinishPrices();
    Check(market.Prices.Count == 201 && fixture.Batches.SequenceEqual([100,100,1]), "Batching and unique marketable IDs");
    var later = Environment.TickCount64 + 6000;
    market.Request(80, stacks, later, false);
    Check(!market.Busy, "Fresh prices reused");
    fixture.Fail = true;
    market.Request(80, stacks, later, true);
    FinishPrices();
    Check(market.Error.Length > 0 && market.Prices[1].Nq == 75, "Failed refresh preserves quotes");
    market.Request(81, [], later, false);
    Check(market.World == 81 && market.Prices.Count == 0, "Home world change clears prices");
}
Console.WriteLine($"Passed {checks} checks.");

internal sealed class PriceHandler : HttpMessageHandler
{
    internal readonly List<int> Batches = [];
    internal bool Fail;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (Fail) return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests));
        var uri = request.RequestUri!;
        if (!uri.AbsoluteUri.StartsWith("https://universalis.app/api/v2/aggregated/80/") || uri.Query.Length != 0)
            throw new InvalidOperationException("Unexpected API route");
        var ids = uri.Segments.Last().Split(',').Select(uint.Parse).ToArray();
        Batches.Add(ids.Length);
        var results = ids.Select(itemId => new { itemId, nq = new { minListing = new { world = new { price = 75 } } } });
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { results }))
        });
    }
}
