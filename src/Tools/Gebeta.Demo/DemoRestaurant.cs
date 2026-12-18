using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// Mill Lounge, the restaurant at the factory gate (docs/demo-data.md): its tables, stations, menu in English and Amharic, store, recipes, waiters, two weeks of
/// shifts sold and closed, and today with guests at the tables. The same every time, apart from the dates, which follow the day it is loaded.
/// </summary>
internal sealed class DemoRestaurant
{
    private const string Outlet = "LOUNGE";
    private const int Days = 14;
    private const decimal Float = 1_500m;
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    private static readonly (string Code, string Name, string Amharic, string Section, decimal Price, bool Fasting)[] Dishes =
    [
        ("M-DORO", "Doro wot", "ዶሮ ወጥ", "Wot", 450m, false), ("M-KEYWOT", "Key wot", "ቀይ ወጥ", "Wot", 320m, false), ("M-TIBS", "Beef tibs", "የበሬ ጥብስ", "Wot", 380m, false),
        ("M-SHIRO", "Shiro", "ሽሮ", "Yetsom", 160m, true), ("M-MISIR", "Misir wot", "ምስር ወጥ", "Yetsom", 170m, true), ("M-BEYAYNET", "Beyaynetu", "በያይነቱ", "Yetsom", 220m, true),
        ("M-BUNA", "Coffee", "ቡና", "Hot drinks", 30m, true), ("M-SHAY", "Tea", "ሻይ", "Hot drinks", 20m, true), ("M-MACCHIATO", "Macchiato", "ማኪያቶ", "Hot drinks", 45m, false),
    ];

    /// <summary>What the store buys each week, and at what price.</summary>
    private static readonly (string Code, string Name, string Uom, decimal Quantity, decimal Rate)[] Supplies =
    [
        ("COFFEE", "Coffee beans, roasted", "kg", 10m, 620m), ("SUGAR", "Sugar", "kg", 15m, 115m), ("TEA", "Tea leaves", "kg", 1m, 500m), ("MILK", "Milk", "l", 20m, 90m),
        ("SHIROFLOUR", "Shiro flour", "kg", 10m, 190m), ("LENTILS", "Red lentils, split", "kg", 12m, 160m), ("VEGETABLES", "Cabbage, carrot and potato", "kg", 14m, 60m),
        ("ONION", "Onions", "kg", 25m, 80m), ("BERBERE", "Berbere", "kg", 4m, 600m), ("OIL", "Cooking oil", "l", 8m, 280m), ("KIBBEH", "Spiced butter (niter kibbeh)", "kg", 3m, 1_100m),
        ("BEEF", "Beef, boneless", "kg", 14m, 900m), ("CHICKEN", "Chicken, whole", "pcs", 7m, 650m), ("EGG", "Eggs", "pcs", 60m, 14m), ("INJERA", "Injera", "pcs", 450m, 18m),
        ("CUP", "Paper cup", "pcs", 150m, 2.5m), ("LUNCHBOX", "Takeaway box", "pcs", 100m, 8m),
    ];

    /// <summary>Ingredients for a number of portions; the last is used for takeaway only.</summary>
    private static readonly (string Dish, decimal Portions, (string Item, decimal Quantity)[] Ingredients, (string Item, decimal Quantity) Takeaway)[] Recipes =
    [
        ("M-DORO", 8m, [("CHICKEN", 1m), ("EGG", 8m), ("ONION", 2m), ("BERBERE", 0.25m), ("KIBBEH", 0.2m), ("INJERA", 16m)], ("LUNCHBOX", 8m)),
        ("M-KEYWOT", 10m, [("BEEF", 1m), ("ONION", 1.5m), ("BERBERE", 0.2m), ("KIBBEH", 0.15m), ("INJERA", 20m)], ("LUNCHBOX", 10m)),
        ("M-TIBS", 5m, [("BEEF", 0.9m), ("ONION", 0.4m), ("OIL", 0.1m), ("INJERA", 10m)], ("LUNCHBOX", 5m)),
        ("M-SHIRO", 10m, [("SHIROFLOUR", 0.8m), ("INJERA", 20m)], ("LUNCHBOX", 10m)),
        ("M-MISIR", 10m, [("LENTILS", 1m), ("ONION", 0.6m), ("BERBERE", 0.1m), ("OIL", 0.2m), ("INJERA", 20m)], ("LUNCHBOX", 10m)),
        ("M-BEYAYNET", 10m, [("LENTILS", 0.6m), ("SHIROFLOUR", 0.3m), ("VEGETABLES", 2m), ("ONION", 0.5m), ("OIL", 0.3m), ("BERBERE", 0.08m), ("INJERA", 25m)], ("LUNCHBOX", 10m)),
        ("M-BUNA", 100m, [("COFFEE", 1.2m), ("SUGAR", 1m)], ("CUP", 100m)),
        ("M-SHAY", 100m, [("TEA", 0.2m), ("SUGAR", 1.5m)], ("CUP", 100m)),
        ("M-MACCHIATO", 50m, [("COFFEE", 0.5m), ("MILK", 5m), ("SUGAR", 0.5m)], ("CUP", 50m)),
    ];

    private readonly Api api;
    private readonly Guid company;
    private readonly Random rng = new(2019);
    private readonly Dictionary<string, Guid> items = [];
    private readonly List<Guid> waiters = [];
    private Guid outlet;
    private List<Guid> tables = [];
    private Guid traveller;
    private int receipt = 4_100;
    private int transaction = 731_000;

    private DemoRestaurant(Api api, Guid company) => (this.api, this.company) = (api, company);

    /// <summary>Adds the restaurant to a demo company that is already there.</summary>
    public static async Task<string> AddAsync(Api api, TextWriter log, DemoClock? clock)
    {
        var demo = (await api.Get("/api/core/companies")).EnumerateArray().FirstOrDefault(c => c.Str("abbreviation") == DemoScript.Abbreviation);
        if (demo.ValueKind == JsonValueKind.Undefined)
        {
            throw new InvalidOperationException($"The demo company ({DemoScript.Abbreviation}) is not in this database; load it first, without --restaurant.");
        }

        return await LoadAsync(api, log, demo.Id(), clock);
    }

    public static async Task<string> LoadAsync(Api api, TextWriter log, Guid company, DemoClock? clock)
    {
        if ((await api.Get($"/api/restaurant/outlets?companyId={company}")).EnumerateArray().Any(o => o.Str("code") == Outlet))
        {
            throw new InvalidOperationException("The demo restaurant (Mill Lounge) is already in this database; nothing was changed.");
        }

        var lounge = new DemoRestaurant(api, company);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Addis).AddHours(-5).DateTime); // the business day begins at five
        log.WriteLine("• Restaurant: the mill lounge, its tables, stations, menu with fasting dishes, store, recipes and waiters");
        await lounge.SetUpAsync(today);
        var bills = 0;
        if (clock is not null)
        {
            log.WriteLine($"• Restaurant: {Days} days of orders, bills and cashier shifts");
            try
            {
                bills = await lounge.PastDaysAsync(clock, today);
            }
            finally
            {
                clock.Now();
            }
        }

        await lounge.TodayAsync();
        return $"Loaded the restaurant \"Mill Lounge\" ({Outlet}): 12 tables, {Dishes.Length} dishes with recipes, 3 waiters, {bills} bills on {(bills > 0 ? Days : 0)} past days, " +
               "and today an open shift with two orders, a paid bill and a guest's request from the QR code on table 5.";
    }

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<Guid> Item(string code, string name, string uom, bool stock, string group) =>
        items[code] = (await api.Post("/api/core/items", new { companyId = company, code, name, uom, isStockItem = stock, group })).Id();

    private async Task SetUpAsync(DateOnly today)
    {
        string[] services = ["DineIn", "Takeaway"];
        var lounge = await api.Post("/api/restaurant/outlets", new
        {
            companyId = company,
            outlet = new
            {
                code = Outlet, name = "Mill Lounge", address = "Factory gate", services, dayStartsAt = "05:00:00", serviceChargePercent = 10m,
                pricesIncludeCharges = false, fastingRule = "ShowFastingFirst", isActive = true,
            },
        });
        outlet = lounge.Id();
        static object Tables(string prefix, int count, int seats) =>
            Enumerable.Range(0, count).Select(i => new { name = $"{prefix}{i + 1}", seats, shape = "Square", x = i % 6 * 2, y = i / 6 * 2 }).ToArray();
        lounge = await api.Put($"/api/restaurant/outlets/{outlet}/floor", new
        {
            rooms = new[] { new { name = "Hall", tables = Tables("", 8, 4) }, new { name = "Terrace", tables = Tables("T", 4, 6) } },
        });
        tables = lounge.GetProperty("rooms").EnumerateArray().SelectMany(r => r.GetProperty("tables").EnumerateArray()).Select(t => t.Id()).ToList();
        string[] hotDrinks = ["Hot drinks"];
        await api.Put($"/api/restaurant/outlets/{outlet}/stations", new
        {
            stations = new[]
            {
                new { id = lounge.GetProperty("stations")[0].Id(), name = "Kitchen", isDefault = true, itemGroups = Array.Empty<string>() },
                new { id = Guid.Empty, name = "Buna", isDefault = false, itemGroups = hotDrinks },
            },
        });

        var lines = new List<object>();
        foreach (var d in Dishes)
        {
            var drink = d.Section == "Hot drinks";
            var itemId = await Item(d.Code, d.Name, "pcs", stock: false, group: drink ? d.Section : "Meals");
            lines.Add(new { itemId, amharicName = d.Amharic, section = d.Section, price = d.Price, isFasting = d.Fasting, packaging = drink ? 5m : 15m });
        }

        var injera = new[] { new { name = "Extra injera", amharicName = "ተጨማሪ እንጀራ", price = 20m } };
        var strong = new[] { new { name = "Extra strong", amharicName = "ጠንካራ", price = 10m } };
        var menu = await api.Post("/api/restaurant/menus", new { companyId = company, name = "Main menu" });
        await api.Put($"/api/restaurant/menus/{menu.Id()}/contents", new
        {
            sections = new[]
            {
                new { name = "Wot", amharicName = "ወጥና ጥብስ", addOns = injera }, new { name = "Yetsom", amharicName = "የጾም", addOns = injera },
                new { name = "Hot drinks", amharicName = "ትኩስ መጠጦች", addOns = strong },
            },
            lines,
        });
        await api.Put($"/api/restaurant/outlets/{outlet}/menus", new { menuId = menu.Id() });

        // The store, filled once a week, and a recipe for every dish.
        var store = (await api.Post("/api/stock/warehouses", new { companyId = company, code = Outlet, name = "Lounge store", isTransit = false })).Id();
        foreach (var s in Supplies)
        {
            await Item(s.Code, s.Name, s.Uom, stock: true, group: s.Code is "CUP" or "LUNCHBOX" ? "Packaging" : "Ingredients");
        }

        foreach (var day in new[] { today.AddDays(-Days - 1), today.AddDays(-(Days / 2) - 1) })
        {
            var bought = await api.Post("/api/stock/entries", new
            {
                companyId = company, purpose = "Receipt", postingDate = D(day), counterAccountCode = "2150", remark = "Lounge supplies for the week",
                lines = Supplies.Select(s => new { itemId = items[s.Code], qty = s.Quantity, rate = s.Rate, targetWarehouseId = store }).ToArray(),
            });
            await api.Post($"/api/stock/entries/{bought.Id()}/submit");
        }

        await api.Put($"/api/restaurant/outlets/{outlet}/store", new { warehouseId = store });
        foreach (var r in Recipes)
        {
            await api.Put($"/api/restaurant/recipes/{items[r.Dish]}", new
            {
                companyId = company, yield = r.Portions,
                ingredients = r.Ingredients.Select(i => new { itemId = items[i.Item], quantity = i.Quantity, takeawayOnly = false })
                    .Append(new { itemId = items[r.Takeaway.Item], quantity = r.Takeaway.Quantity, takeawayOnly = true }).ToArray(),
            });
        }

        await WaitersAsync(today.AddDays(-30));
        traveller = (await api.Post("/api/core/parties", new { companyId = company, name = "Rift Valley Tour and Travel", type = "Customer", tin = "0040000777" })).Id();
        await api.Put($"/api/restaurant/outlets/{outlet}/guest-ordering", new { enabled = true });
    }

    /// <summary>Three waiters, hired like everyone else, with a salary.</summary>
    private async Task WaitersAsync(DateOnly hired)
    {
        var structure = (await api.Get($"/api/payroll/structures?companyId={company}")).EnumerateArray().First(s => s.Str("name") == "Standard staff").Id();
        var centre = (await api.Get($"/api/core/cost-centers?companyId={company}")).EnumerateArray().First(c => c.Str("code") == "SALES").Id();
        var n = 0;
        foreach (var (first, father, grandfather, gender) in new[] { ("Hana", "Tesfaye", "Lemma", "Female"), ("Biruk", "Assefa", "Negash", "Male"), ("Rahel", "Mekonnen", "Abera", "Female") })
        {
            n++;
            var e = (await api.Post("/api/core/employees", new
            {
                companyId = company, firstName = first, fatherName = father, grandfatherName = grandfather, gender, dateOfJoining = D(hired), tin = $"00400990{n:D2}",
            })).Id();
            await api.Post($"/api/hr/employees/{e}/jobs", new { fromDate = D(hired), designation = "Waiter", department = "Mill Lounge", location = "Adama", reason = "Hire" });
            await api.Post("/api/payroll/assignments", new { employeeId = e, structureId = structure, @base = 5_500m, fromDate = D(hired) });
            await api.Put($"/api/payroll/employees/{e}/profile", new
            {
                paymentMethod = "BankTransfer", bankName = "Commercial Bank of Ethiopia", bankAccountNumber = $"100099{n:D7}", pensionNumber = $"POESSA-99{n:D4}", costCenterId = centre,
            });
            waiters.Add(e);
        }
    }

    /// <summary>Each day a shift opens at half past six, guests come one after another, and the drawer is counted at half past nine in the evening.</summary>
    private async Task<int> PastDaysAsync(DemoClock clock, DateOnly today)
    {
        var fasts = (await api.Get($"/api/restaurant/fasting-days?from={D(today.AddDays(-Days))}&to={D(today)}")).EnumerateArray().Select(f => f.Str("date")).ToHashSet();
        var bills = 0;
        for (var i = 0; i < Days; i++)
        {
            var day = today.AddDays(i - Days);
            DateTimeOffset At(int minutes) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Addis).AddMinutes(minutes);
            clock.Set(At(390));
            var shift = (await api.Post("/api/restaurant/shifts", new { outletId = outlet, openingFloat = Float })).Id();
            var count = (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 14 : 10) + rng.Next(3);
            for (var k = 0; k < count; k++)
            {
                var opens = 450 + (k * 800 / count); // from 07:30; each has paid before the next one orders, so numbers follow the time
                clock.Set(At(opens + rng.Next(8)));
                var special = (i, k) switch { (4, 3) => "cancel dish", (8, 5) => "waste", (10, 2) => "cancel", (6, 4) => "refund", (2, 5) or (9, 6) => "discount", (5, 4) => "credit", (11, 4) => "tin", _ => null };
                bills += await SellAsync(clock, breakfast: opens < 630, fasts.Contains(D(day)), special) ? 1 : 0;
            }

            clock.Set(At(1290));
            var expected = (await api.Get($"/api/restaurant/outlets/{outlet}/shifts")).EnumerateArray().First(s => s.Id() == shift).GetProperty("expectedCash").GetDecimal();
            var (difference, remark) = i switch { 4 => (-20m, "Change given wrongly at lunch"), 11 => (5m, "A guest left the change"), _ => (0m, (string?)null) };
            await api.Post($"/api/restaurant/shifts/{shift}/close", new { countedCash = expected + difference, remark });
        }

        return bills;
    }

    /// <summary>One order from the first dish to the money; false when it was cancelled.</summary>
    private async Task<bool> SellAsync(DemoClock clock, bool breakfast, bool fasting, string? special)
    {
        var takeaway = special is null && rng.Next(5) == 0;
        var guests = takeaway ? 1 : 1 + rng.Next(4);
        var dishes = new Dictionary<string, decimal>();
        void Add(string dish) => dishes[dish] = dishes.GetValueOrDefault(dish) + 1m;
        for (var g = 0; g < guests; g++)
        {
            if (!breakfast || special is not null)
            {
                string[] meals = rng.Next(100) < (fasting ? 75 : 35) ? ["M-SHIRO", "M-MISIR", "M-BEYAYNET", "M-BEYAYNET"] : ["M-TIBS", "M-TIBS", "M-KEYWOT", "M-DORO"];
                Add(meals[rng.Next(meals.Length)]);
            }

            if (breakfast || rng.Next(3) > 0)
            {
                string[] drinks = fasting ? ["M-BUNA", "M-BUNA", "M-SHAY", "M-MACCHIATO"] : ["M-BUNA", "M-MACCHIATO", "M-SHAY"];
                Add(drinks[rng.Next(drinks.Length)]);
            }
        }

        if (special is "cancel dish" or "waste")
        {
            (guests, dishes) = (3, new() { ["M-SHIRO"] = 3m, ["M-BUNA"] = 2m }); // something is left to serve and to pay
        }

        string[] injera = ["Extra injera"];
        var order = await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = outlet, service = takeaway ? "Takeaway" : "DineIn", tableIds = takeaway ? [] : new[] { tables[rng.Next(tables.Count)] },
            waiterId = waiters[rng.Next(waiters.Count)], guest = new { guests },
            dishes = dishes.Select(d => new { itemId = items[d.Key], quantity = d.Value, addOns = d.Key is "M-TIBS" or "M-BEYAYNET" && rng.Next(3) == 0 ? injera : null }).ToArray(),
        });
        var id = order.Id();
        if (special == "cancel")
        {
            clock.Forward(4);
            await api.Post($"/api/restaurant/orders/{id}/cancel", new { reason = "The guests could not wait" });
            foreach (var t in order.GetProperty("tickets").EnumerateArray())
            {
                await api.Put($"/api/restaurant/orders/{id}/tickets/{t.Id()}", new { status = "Dismissed" }); // the kitchen has seen it
            }

            return false;
        }

        if (special == "cancel dish")
        {
            clock.Forward(2);
            await CancelOneAsync(order, "The guest chose something else");
        }

        clock.Forward(3);
        var tickets = order.GetProperty("tickets").EnumerateArray().Select(t => t.Id()).ToList();
        foreach (var t in tickets)
        {
            await api.Put($"/api/restaurant/orders/{id}/tickets/{t}", new { status = "Preparing" });
        }

        clock.Forward(6 + rng.Next(10));
        if (special == "waste")
        {
            await CancelOneAsync(order, "Burnt in the kitchen");
        }

        foreach (var t in tickets)
        {
            await api.Put($"/api/restaurant/orders/{id}/tickets/{t}", new { status = "Ready" });
            await api.Post($"/api/restaurant/orders/{id}/tickets/{t}/serve");
        }

        clock.Forward(takeaway ? 1 : 12 + rng.Next(10));
        await PayAsync(clock, id, special);
        return true;
    }

    private Task<JsonElement> CancelOneAsync(JsonElement order, string reason) =>
        api.Post($"/api/restaurant/orders/{order.Id()}/dishes/{order.GetProperty("lines")[0].Id()}/cancel", new { quantity = 1m, reason });

    private async Task PayAsync(DemoClock clock, Guid order, string? special)
    {
        decimal? discountPercent = special == "discount" ? 10m : null;
        var total = (await api.Post("/api/restaurant/bills/preview", new { orderId = order, discountPercent })).GetProperty("total").GetDecimal();
        var method = special switch { "credit" => "Credit", "refund" => "Cash", _ => rng.Next(100) switch { < 45 => "Cash", < 80 => "Telebirr", < 92 => "CbeBirr", _ => "Card" } };
        object Payment(string by, decimal amount) => new
        {
            method = by, amount, transactionNumber = by is "Telebirr" or "CbeBirr" ? $"DEMO{++transaction}" : null,
            tendered = by == "Cash" ? Math.Ceiling(amount / 100m) * 100m : (decimal?)null,
        };
        var split = special is null && total > 1_000m && method != "Cash";
        var bill = await api.Post("/api/restaurant/bills", new
        {
            id = Guid.CreateVersion7(), orderId = order, discountPercent, discountReason = discountPercent is null ? null : "Factory staff",
            buyer = special switch
            {
                "credit" => new { customerId = (Guid?)traveller, name = (string?)null, tin = (string?)null },
                "tin" => new { customerId = (Guid?)null, name = (string?)"Awash Consulting PLC", tin = (string?)"0040000778" },
                _ => null,
            },
            payments = split ? [Payment("Cash", 500m), Payment(method, total - 500m)] : new[] { Payment(method, total) },
            fiscalReceiptNumber = $"{++receipt:D8}",
        });
        if (special == "refund")
        {
            clock.Forward(5);
            await api.Post($"/api/restaurant/bills/{bill.Id()}/refund", new { key = Guid.CreateVersion7(), method = "Cash", amount = 50m, reason = "The food came cold" });
        }
    }

    /// <summary>The shift of the day: guests at a table, one order to take away, two coffees paid, and a request from a guest's phone.</summary>
    private async Task TodayAsync()
    {
        await api.Post("/api/restaurant/shifts", new { outletId = outlet, openingFloat = Float });
        string[] extra = ["Extra injera"];
        var table = await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = outlet, service = "DineIn", tableIds = new[] { tables[2] }, waiterId = waiters[0], guest = new { guests = 3 },
            dishes = new object[]
            {
                new { itemId = items["M-BEYAYNET"], quantity = 2m, addOns = extra }, new { itemId = items["M-TIBS"], quantity = 1m, note = "Well done" }, new { itemId = items["M-BUNA"], quantity = 3m },
            },
        });
        await api.Put($"/api/restaurant/orders/{table.Id()}/tickets/{table.GetProperty("tickets")[0].Id()}", new { status = "Preparing" }); // the kitchen has begun
        await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = outlet, service = "Takeaway", waiterId = waiters[1], guest = new { guests = 1, name = "Hana" },
            dishes = new object[] { new { itemId = items["M-SHIRO"], quantity = 2m } },
        });
        var coffees = await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = outlet, service = "Takeaway", waiterId = waiters[1], guest = new { guests = 1 },
            dishes = new object[] { new { itemId = items["M-BUNA"], quantity = 2m } },
        });
        await api.Post("/api/restaurant/bills", new
        {
            id = Guid.CreateVersion7(), orderId = coffees.Id(), fiscalReceiptNumber = $"{++receipt:D8}",
            payments = new[] { new { method = "Telebirr", amount = coffees.GetProperty("total").GetDecimal(), transactionNumber = "DEMO4K7Q21" } },
        });
        var codes = await api.Post($"/api/restaurant/outlets/{outlet}/table-codes");
        var code = codes.EnumerateArray().First(c => c.Str("table") == "5").Str("code");
        await api.Post($"/api/restaurant/guest/{code}/requests", new
        {
            id = Guid.CreateVersion7(), kind = "Order", guests = 2, dishes = new object[] { new { itemId = items["M-MISIR"], quantity = 2m }, new { itemId = items["M-SHAY"], quantity = 2m } },
        });
    }
}
