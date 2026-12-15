using System.Net;
using System.Text.Json;

namespace InventoryPlus;

internal sealed record Quote(int? Nq, int? Hq, long Uploaded, long Fetched);
internal sealed record MarketRow(Stack Stack, int? Unit, string Status, long Uploaded)
{
    internal long? Total => (long?)Unit * Stack.Key.Count;
    // Binding belongs to the individual copy, including housing items. The raw
    // SpiritbondOrCollectability field can be nonzero even below 1% spiritbond.
    internal static bool Eligible(Stack s) => s.Item.Marketable && (s.Key.Flags & ~1) == 0 &&
        s.Key.Id != 0 && s.Key.Count > 0 && s.Key.Bond == 0;

    internal static MarketRow Evaluate(Stack s, IReadOnlyDictionary<uint, Quote> book)
    {
        if (!Eligible(s))
        {
            bool bound = s.Key.Bond != 0 && (s.Key.Flags & ~1) == 0;
            return new(s, null, bound ? "Market prohibited (bound)" : "Market prohibited", 0);
        }
        if (!book.TryGetValue(s.Key.Id, out var quote)) return new(s, null, "No data", 0);
        var price = s.Key.Hq ? quote.Hq : quote.Nq;
        return new(s, price, price.HasValue ? "" : "No listing", quote.Uploaded);
    }

    internal bool Matches(string search, bool pricedOnly, bool hideProhibited) =>
        (!pricedOnly || Unit.HasValue) && (!hideProhibited || Eligible(Stack)) && Stack.Matches(search);

    internal static MarketRow[] Sort(IEnumerable<MarketRow> rows, int mode) => (mode switch
    {
        1 => rows.OrderByDescending(x => x.Unit),
        2 => rows.OrderBy(x => !x.Total.HasValue).ThenBy(x => x.Total),
        3 => rows.OrderBy(x => !x.Unit.HasValue).ThenBy(x => x.Unit),
        4 => rows.OrderBy(x => x.Stack.Name, StringComparer.OrdinalIgnoreCase),
        5 => rows.OrderByDescending(x => x.Stack.Key.Count),
        _ => rows.OrderByDescending(x => x.Total)
    }).ThenBy(x => x.Stack.Item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
}

// Only this class performs HTTP. The worker receives a world number and distinct
// base IDs, never a game object, a character identifier or a stack count.
internal sealed class MarketClient : IDisposable
{
    private readonly HttpClient http;
    private readonly Dictionary<uint, Quote> cache = new();
    private CancellationTokenSource? cancel;
    private Task<Reply>? pending;
    private sealed record Reply(Dictionary<uint, Quote> Data, string Error);
    internal uint World { get; private set; }
    internal int Revision { get; private set; }
    internal string Error { get; private set; } = "";
    internal bool Busy => pending != null;
    internal long RetryAfter { get; private set; }
    internal IReadOnlyDictionary<uint, Quote> Prices => cache;

    internal MarketClient(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false, UseCookies = false
        }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 4_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("InventoryPlus/0.3 (+https://github.com/finor-a/inventory-plus-ffxiv-dalamud)");
    }

    internal void Cancel()
    {
        cancel?.Cancel();
        cancel?.Dispose();
        cancel = null;
        pending = null;
    }
    public void Dispose() { Cancel(); http.Dispose(); }

    // Poll and merge on the UI thread. Closing the window detaches an old request.
    internal void Poll(long now)
    {
        if (pending is not { IsCompletedSuccessfully: true } done) return;
        var reply = done.Result;
        pending = null;
        cancel?.Dispose();
        cancel = null;
        foreach (var (id, value) in reply.Data) cache[id] = value;
        Error = reply.Error;
        if (Error.Length > 0) RetryAfter = now + 60_000;
        Revision++;
    }

    internal void Request(uint world, IEnumerable<Stack> stacks, long now, bool force)
    {
        if (World != world)
        {
            Cancel();
            cache.Clear();
            Error = "";
            RetryAfter = 0;
            World = world;
            Revision++;
        }
        if (world == 0 || Busy || now < RetryAfter) return;
        var ids = stacks.Where(MarketRow.Eligible).Select(s => s.Key.Id).Distinct().Order()
            .Where(id => force || !cache.TryGetValue(id, out var q) || now - q.Fetched >= 300_000).ToArray();
        if (ids.Length == 0) return;
        Error = "";
        RetryAfter = now + (force ? 30_000 : 5_000);
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        pending = Task.Run(() => Download(world, ids, token));
    }

    private async Task<Reply> Download(uint world, uint[] ids, CancellationToken token)
    {
        var data = new Dictionary<uint, Quote>();
        try
        {
            foreach (var batch in ids.Chunk(100))
            {
                token.ThrowIfCancellationRequested();
                var url = $"https://universalis.app/api/v2/aggregated/{world}/{string.Join(",", batch)}";
                using var response = await http.GetAsync(url, token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    return new(data, "Universalis rate limit. Retry later.");
                response.EnsureSuccessStatusCode();
                var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
                var part = Parse(bytes, batch, world, Environment.TickCount64);
                foreach (var pair in part) data.Add(pair.Key, pair.Value);
            }
            return new(data, data.Count == ids.Length ? "" : "Incomplete response. Some prices may be cached.");
        }
        catch (OperationCanceledException) { return new(data, "Request timed out. Cached prices kept."); }
        catch (Exception) { return new(data, "Universalis unavailable. Cached prices kept."); }
    }

    internal static Dictionary<uint, Quote> Parse(byte[] bytes, uint[] ids, uint world, long now)
    {
        using var doc = JsonDocument.Parse(bytes);
        var result = new Dictionary<uint, Quote>();
        var wanted = ids.ToHashSet();
        foreach (var row in doc.RootElement.GetProperty("results").EnumerateArray())
        {
            var id = row.GetProperty("itemId").GetUInt32();
            if (!wanted.Contains(id)) continue;
            long time = 0;
            if (row.TryGetProperty("worldUploadTimes", out var times) && times.ValueKind == JsonValueKind.Array)
                foreach (var entry in times.EnumerateArray())
                    if (entry.GetProperty("worldId").GetUInt32() == world)
                        time = entry.GetProperty("timestamp").GetInt64();
            result[id] = new(Price(row, "nq", world), Price(row, "hq", world), time, now);
        }
        return result;
    }

    private static int? Price(JsonElement row, string quality, uint world)
    {
        foreach (var key in new[] { quality, "minListing", "world" })
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty(key, out var child)) return null;
            row = child;
        }
        if (row.ValueKind != JsonValueKind.Object ||
            row.TryGetProperty("worldId", out var src) && src.ValueKind == JsonValueKind.Number && src.GetUInt32() != world)
            return null;
        return row.TryGetProperty("price", out var p) && p.ValueKind == JsonValueKind.Number &&
            p.TryGetInt32(out int price) && price > 0 ? price : null;
    }
}
