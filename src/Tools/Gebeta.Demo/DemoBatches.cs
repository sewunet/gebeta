using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// Batches and expiry dates on two items, turned on after their stock was there (as a real company would): pasta in the finished goods store by production lot,
/// one lot close to its date; milk in the lounge store with an expired batch partly written off and a fresh delivery from the dairy.
/// </summary>
internal static class DemoBatches
{
    /// <summary>Adds the batches to a demo company that is already there.</summary>
    public static async Task<string> AddAsync(Api api, TextWriter log, DemoClock? clock)
    {
        var demo = (await api.Get("/api/core/companies")).EnumerateArray().FirstOrDefault(c => c.Str("abbreviation") == DemoScript.Abbreviation);
        return demo.ValueKind == JsonValueKind.Undefined
            ? throw new InvalidOperationException($"The demo company ({DemoScript.Abbreviation}) is not in this database; load it first, without --batches.")
            : await LoadAsync(api, log, demo.Id(), clock);
    }

    public static async Task<string> LoadAsync(Api api, TextWriter log, Guid company, DemoClock? clock)
    {
        clock?.Now();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var items = (await api.Get($"/api/core/items?companyId={company}")).EnumerateArray().ToList();
        var warehouses = (await api.Get($"/api/stock/warehouses?companyId={company}")).EnumerateArray().ToDictionary(w => w.Str("code"), w => w.Id());
        JsonElement Item(string code) => items.FirstOrDefault(i => i.Str("code") == code);
        if (items.Any(i => i.TryGetProperty("tracksBatches", out var t) && t.GetBoolean()))
        {
            throw new InvalidOperationException("The demo company already keeps items in batches; nothing was changed.");
        }

        log.WriteLine("• Batches: pasta by production lot (one close to its date), milk with an expired batch partly written off and a fresh delivery");
        async Task TurnOn(JsonElement item, int shelfLife) => await api.Put($"/api/core/items/{item.Id()}", new
        {
            name = item.Str("name"), uom = item.Str("uom"), group = item.TryGetProperty("group", out var g) ? g.GetString() : null, isStockItem = true, isActive = true,
            tracksBatches = true, shelfLifeDays = shelfLife,
        });

        async Task<decimal> NoBatch(Guid item, Guid warehouse) =>
            (await api.Get($"/api/stock/items/{item}/batches")).GetProperty("noBatch").EnumerateArray().Where(w => w.G("warehouseId") == warehouse).Sum(w => w.GetProperty("qty").GetDecimal());

        async Task Assign(Guid item, Guid warehouse, string number, decimal qty, DateOnly expiry, DateOnly made) =>
            await api.Post($"/api/stock/items/{item}/batches/assign", new { warehouseId = warehouse, number, qty, expiry = D(expiry), madeOn = D(made) });

        var count = 0;
        if (Item("PASTA20") is { ValueKind: JsonValueKind.Object } pasta && warehouses.TryGetValue("FG", out var fg))
        {
            await TurnOn(pasta, 365);
            var there = await NoBatch(pasta.Id(), fg);
            var older = Math.Floor(there * 0.3m);
            var newer = Math.Floor(there * 0.5m);
            if (older > 0)
            {
                await Assign(pasta.Id(), fg, "P-2018-312", older, today.AddDays(18), today.AddDays(-347));
                count++;
            }

            if (newer > 0)
            {
                await Assign(pasta.Id(), fg, "P-2019-041", newer, today.AddDays(320), today.AddDays(-45));
                count++;
            }
        }

        if (Item("MILK") is { ValueKind: JsonValueKind.Object } milk && warehouses.TryGetValue("LOUNGE", out var lounge))
        {
            await TurnOn(milk, 7);
            var there = await NoBatch(milk.Id(), lounge);
            var expired = Math.Min(there, 6m);
            if (expired > 0)
            {
                await Assign(milk.Id(), lounge, "HD-1209", expired, today.AddDays(-2), today.AddDays(-9));
                var writeOff = await api.Post("/api/stock/entries", new
                {
                    companyId = company, purpose = "Issue", postingDate = D(today), writeOff = true, remark = "Milk past its date, poured away",
                    lines = new[] { new { itemId = milk.Id(), qty = Math.Min(expired, 4m), sourceWarehouseId = lounge, batches = new[] { new { number = "HD-1209", qty = Math.Min(expired, 4m) } } } },
                });
                await api.Post($"/api/stock/entries/{writeOff.Id()}/submit");
                count++;
            }

            var delivery = await api.Post("/api/stock/entries", new
            {
                companyId = company, purpose = "Receipt", postingDate = D(today), reference = "DN-1221", remark = "Fresh milk for the lounge from the dairy",
                lines = new[] { new { itemId = milk.Id(), qty = 20m, rate = 90m, targetWarehouseId = lounge, batches = new[] { new { number = "HD-1221", qty = 20m, madeOn = D(today.AddDays(-1)) } } } },
            });
            await api.Post($"/api/stock/entries/{delivery.Id()}/submit");
            count++;
        }

        return $"Batches: {count} batches on pasta and milk.";
    }
}
