using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// Abay Food Complex PLC, a flour and pasta factory in Adama, from the start of fiscal year 2019 E.C. (Hamle 1, 2018 = 8 July 2026) to Hidar 12, 2019
/// (21 November 2026): opening balances, wheat bought from a farmers' cooperative union, milling and pasta work orders with job-card time, sales to
/// distributors and bakeries with VAT and withholding, payments, rent by Ethiopian month, a budget, cash counters, twelve employees with leave,
/// attendance, overtime, piece work and two submitted payroll months (Meskerem and Tikimt), and maintenance with a breakdown still open.
/// Everything goes through the API, so numbers (SINV-2019-…, PO-2019-…), VAT, withholding and the checks are the system's own.
/// </summary>
internal static class DemoScript
{
    public const string Abbreviation = "AFC";
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    /// <summary>The mill's electricity budget by month, Hamle to Sene: higher in the busy months after the main harvest.</summary>
    private static readonly decimal[] MillElectricity = [70_000m, 72_000m, 74_000m, 78_000m, 82_000m, 85_000m, 85_000m, 85_000m, 85_000m, 82_000m, 78_000m, 74_000m];

    /// <summary>Days the factory does not work in the demo: Sundays, Enkutatash and Meskel.</summary>
    private static readonly HashSet<DateOnly> Closed = [new(2026, 9, 11), new(2026, 9, 27)];

    /// <summary>The twelve base employees' jobs on hiring.</summary>
    private static readonly Dictionary<string, (string Designation, string Department)> Jobs = new()
    {
        ["tesfaye"] = ("General manager", "Management"), ["meron"] = ("Finance manager", "Finance"), ["dawit"] = ("Mill operator", "Flour mill"),
        ["selam"] = ("Mill operator", "Flour mill"), ["yonas"] = ("Pasta line operator", "Pasta plant"), ["hirut"] = ("Packer", "Packing"), ["almaz"] = ("Packer", "Packing"),
        ["abebe"] = ("Mechanic", "Mechanical maintenance"), ["bereket"] = ("Electrician", "Electrical maintenance"), ["tigist"] = ("HR officer", "Human resources"),
        ["samuel"] = ("Sales officer", "Sales"), ["kidist"] = ("Cashier", "Sales"),
    };

    /// <summary>The company's id once loaded (for checks after the load).</summary>
    public static Guid CompanyId { get; private set; }

    /// <param name="volume">Also load at least 100 records of every kind (<see cref="DemoVolume"/>).</param>
    public static async Task<string> RunAsync(Api api, TextWriter log, bool volume = false)
    {
        var more = volume ? new DemoVolume(api, log) : null;
        var companies = await api.Get("/api/core/companies");
        if (companies.EnumerateArray().Any(c => c.Str("abbreviation") == Abbreviation))
        {
            throw new InvalidOperationException($"The demo company ({Abbreviation}) is already in this database; nothing was changed.");
        }

        void Step(string text) => log.WriteLine($"• {text}");

        // ── Company, chart, cost centres, banks, holidays ──────────────────────────────────────────────────────────────────────────────────────────
        Step("Company, chart of accounts, cost centres, bank accounts");
        var company = await api.Post("/api/core/companies", new
        {
            name = "Abay Food Complex PLC", abbreviation = Abbreviation, legalForm = "PrivateLimitedCompany", tin = "0040000001",
            vatRegistrationNumber = "VAT-0040000001", tradeLicenseNumber = "AD/14/2011/3378",
        });
        var id = company.Id();
        CompanyId = id;
        await api.PostIfNew($"/api/accounting/companies/{id}/chart", new { });
        async Task<Guid> Centre(string code, string name) => (await api.Post("/api/core/cost-centers", new { companyId = id, code, name })).Id();
        var mill = await Centre("MILL", "Flour mill");
        var pastaCentre = await Centre("PASTA", "Pasta plant");
        var admin = await Centre("ADMIN", "Head office");
        var salesCentre = await Centre("SALES", "Sales and distribution");
        var cbe = await api.Post("/api/accounting/bank-accounts", new { companyId = id, name = "Main current account", bankName = "Commercial Bank of Ethiopia", accountNumber = "1000234567891" });
        var awash = await api.Post("/api/accounting/bank-accounts", new { companyId = id, name = "Payroll account", bankName = "Awash Bank", accountNumber = "01320456789000" });
        var bank = cbe.Str("ledgerAccountCode");
        await api.Post("/api/accounting/opening-balances", new
        {
            companyId = id, date = "2026-07-07",
            lines = new object[]
            {
                new { accountCode = bank, debit = 9_500_000m, credit = 0m },
                new { accountCode = awash.Str("ledgerAccountCode"), debit = 600_000m, credit = 0m },
                new { accountCode = "1500", debit = 22_000_000m, credit = 0m },
                new { accountCode = "1590", debit = 0m, credit = 6_621_666.67m }, // depreciation to date of the assets in the register (below)
                new { accountCode = "3100", debit = 0m, credit = 20_000_000m },
                new { accountCode = "3200", debit = 0m, credit = 5_478_333.33m },
            },
        });
        // Islamic holidays are announced each year; these dates are this demo's, to be corrected when announced.
        await api.PostIfNew("/api/core/holidays", new { date = "2027-05-17", name = "Eid al-Adha (Arafa)", amharicName = "ኢድ አልአድሃ (አረፋ)" });
        await api.PostIfNew("/api/core/holidays", new { date = "2027-08-15", name = "Mawlid", amharicName = "መውሊድ" });

        // ── Items, warehouses, parties ─────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Items, warehouses, customers and suppliers");
        async Task<Guid> Item(string code, string name, string uom, bool stock = true, string? group = null) =>
            (await api.Post("/api/core/items", new { companyId = id, code, name, uom, isStockItem = stock, group })).Id();
        var wheat = await Item("WHEAT", "Wheat, milling grade", "qt", group: "Raw materials");
        var flour = await Item("FLOUR50", "Wheat flour, 50 kg bag", "bag", group: "Finished goods");
        var pasta = await Item("PASTA20", "Pasta, carton of 20 × 500 g", "ctn", group: "Finished goods");
        var bran = await Item("BRAN", "Wheat bran", "qt", group: "By-products");
        var ppBag = await Item("PPBAG50", "Woven PP bag, 50 kg, printed", "pcs", group: "Packaging");
        var carton = await Item("CARTON20", "Pasta carton, printed", "pcs", group: "Packaging");
        var bearing = await Item("BRG-6310", "Ball bearing 6310", "pcs", group: "Spare parts");
        var belt = await Item("VBELT-B68", "V-belt B68", "pcs", group: "Spare parts");
        await Item("TRANSPORT", "Transport service", "trip", stock: false, group: "Services");
        async Task<Guid> Warehouse(string code, string name, bool isTransit = false) => (await api.Post("/api/stock/warehouses", new { companyId = id, code, name, isTransit })).Id();
        var raw = await Warehouse("RAW", "Raw material store");
        var fg = await Warehouse("FG", "Finished goods store");
        var spares = await Warehouse("SPARES", "Spare parts store");
        var addis = await Warehouse("ADDIS", "Addis Ababa sales depot (Kality)");
        var rejects = await Warehouse("REJECTS", "Damaged and rejected goods");
        var onTheRoad = await Warehouse("TRANSIT", "Goods on the road, Adama–Addis", isTransit: true);
        await api.Put($"/api/stock/items/{ppBag}/reorder-levels", new { levels = new[] { new { warehouseId = raw, level = 2_000m, reorderQty = 6_000m } } });
        await api.Put($"/api/stock/items/{bearing}/reorder-levels", new { levels = new[] { new { warehouseId = spares, level = 4m, reorderQty = 6m } } });

        async Task<Guid> Party(string name, string type, string tin, string? vat = null, decimal? creditLimit = null, string? phone = null) =>
            (await api.Post("/api/core/parties", new { companyId = id, name, type, tin, vatRegistrationNumber = vat, phone, creditLimit })).Id();
        var arsi = await Party("Arsi Wheat Farmers' Cooperative Union", "Supplier", "0040000101", "VAT-0040000101", phone: "+251 22 331 0000");
        var packaging = await Party("Adama Packaging PLC", "Supplier", "0040000102", "VAT-0040000102");
        var bearings = await Party("Ethio Bearings Trading", "Supplier", "0040000103", "VAT-0040000103");
        var landlord = await Party("Gelan Industrial Properties PLC", "Supplier", "0040000104", "VAT-0040000104");
        var power = await Party("Adama Power Distribution", "Supplier", "0040000105", "VAT-0040000105");
        var entoto = await Party("Entoto Flour Distributors PLC", "Customer", "0040000201", "VAT-0040000201", 3_000_000m);
        var hawassa = await Party("Hawassa Bakeries Union", "Customer", "0040000202", "VAT-0040000202", 2_000_000m);
        var merkato = await Party("Merkato Wholesale Traders", "Customer", "0040000203", "VAT-0040000203", 1_500_000m);
        var bole = await Party("Bole Supermarket", "Customer", "0040000204", "VAT-0040000204", 900_000m);
        var direDawa = await Party("Dire Dawa Trading PLC", "Customer", "0040000205", "VAT-0040000205", 1_200_000m);

        // ── Buying: agreement, orders, receipts, supplier invoices, payments ───────────────────────────────────────────────────────────────────
        Step("Purchase orders, goods received, supplier invoices and payments");
        var agreement = await api.Post("/api/buying/agreements", new
        {
            companyId = id, supplierId = arsi, agreementDate = "2026-07-08", validFrom = "2026-07-08", validTo = "2027-07-07", amountLimit = 25_000_000m,
            lines = new[] { new { itemId = wheat, rate = 6_400m } },
        });
        await api.Post($"/api/buying/agreements/{agreement.Id()}/submit");

        async Task<JsonElement> Order(Guid supplier, string date, string requiredBy, params object[] lines)
        {
            var draft = await api.Post("/api/buying/purchase-orders", new { companyId = id, supplierId = supplier, orderDate = date, requiredBy, lines });
            return await api.Post($"/api/buying/purchase-orders/{draft.Id()}/submit");
        }

        async Task<JsonElement> Stock(object body)
        {
            var draft = await api.Post("/api/stock/entries", body);
            return await api.Post($"/api/stock/entries/{draft.Id()}/submit");
        }

        async Task<JsonElement> Receive(JsonElement order, Guid supplier, string date, Guid warehouse, params (Guid Item, decimal Qty, decimal Rate)[] lines) =>
            await Stock(new
            {
                companyId = id, purpose = "Receipt", postingDate = date, partyId = supplier, reference = order.Str("number"),
                lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, rate = l.Rate, targetWarehouseId = warehouse }).ToArray(),
            });

        async Task<JsonElement> Invoice(object body)
        {
            var draft = await api.Post("/api/accounting/invoices", body);
            return await api.Post($"/api/accounting/invoices/{draft.Id()}/submit");
        }

        async Task<JsonElement> Bill(Guid supplier, string date, string number, string? order, params (Guid? Item, string Description, decimal Qty, decimal Rate, string Account, bool Service)[] lines) =>
            await Invoice(new
            {
                kind = "Purchase", companyId = id, partyId = supplier, postingDate = date, supplierInvoiceNumber = number, orderReference = order,
                lines = lines.Select(l => new { itemId = l.Item, description = l.Description, quantity = l.Qty, rate = l.Rate, accountCode = l.Account, isService = l.Service }).ToArray(),
            });

        async Task Pay(JsonElement invoice, string date, string reference, decimal? amount = null) =>
            await api.Post("/api/accounting/payments", new
            {
                invoiceId = invoice.Id(), amount = amount ?? invoice.GetProperty("payableAmount").GetDecimal(), postingDate = date, reference, bankAccountCode = bank,
            });

        var poWheat1 = await Order(arsi, "2026-07-15", "2026-07-20", new { itemId = wheat, qty = 600m, rate = 6_400m, warehouseId = raw });
        await Receive(poWheat1, arsi, "2026-07-20", raw, (wheat, 600m, 6_400m));
        var billWheat1 = await Bill(arsi, "2026-07-22", "AWFCU-2018-0311", poWheat1.Str("number"), (wheat, "Wheat, milling grade", 600m, 6_400m, "2150", false));
        await Pay(billWheat1, "2026-08-05", "CBE TT 7781203");

        var poPack = await Order(packaging, "2026-07-16", "2026-07-25",
            new { itemId = ppBag, qty = 6_000m, rate = 45m, warehouseId = raw }, new { itemId = carton, qty = 4_000m, rate = 38m, warehouseId = raw });
        await Receive(poPack, packaging, "2026-07-25", raw, (ppBag, 6_000m, 45m), (carton, 4_000m, 38m));
        var billPack = await Bill(packaging, "2026-07-27", "APK-1187", poPack.Str("number"),
            (ppBag, "Woven PP bag, 50 kg", 6_000m, 45m, "2150", false), (carton, "Pasta carton", 4_000m, 38m, "2150", false));
        await Pay(billPack, "2026-08-20", "CBE TT 7790455", 300_000m); // part paid: the rest is owed

        var poWheat2 = await Order(arsi, "2026-09-20", "2026-09-25", new { itemId = wheat, qty = 500m, rate = 6_400m, warehouseId = raw });
        await Receive(poWheat2, arsi, "2026-09-25", raw, (wheat, 500m, 6_400m));
        var billWheat2 = await Bill(arsi, "2026-09-28", "AWFCU-2019-0042", poWheat2.Str("number"), (wheat, "Wheat, milling grade", 500m, 6_400m, "2150", false));
        await Pay(billWheat2, "2026-10-15", "CBE TT 7912870");

        // Firewood for the boiler from a local seller without a TIN, who gives no invoice: the mill makes out a purchase voucher (PV-) she signs.
        var localSellers = await api.Post("/api/core/parties", new { companyId = id, name = "Local sellers (no TIN)", type = "Supplier" });
        var firewood = await Invoice(new
        {
            kind = "Purchase", companyId = id, partyId = localSellers.Id(), postingDate = "2026-10-20",
            seller = new { name = "W/ro Bekelech Tadesse", idNumber = "AD/14/0567321", address = "Adama, Boku Shenen kebele 06", phone = "+251 91 245 7788" },
            lines = new[] { new { description = "Firewood for the boiler, m³", quantity = 8m, rate = 1_050m, accountCode = "6900", isService = false } },
        });
        await Pay(firewood, "2026-10-20", "Cash at the gate");

        var poSpares = await Order(bearings, "2026-10-05", "2026-10-12",
            new { itemId = bearing, qty = 6m, rate = 6_800m, warehouseId = spares }, new { itemId = belt, qty = 10m, rate = 1_450m, warehouseId = spares });
        var sparesIn = await Receive(poSpares, bearings, "2026-10-12", spares, (bearing, 6m, 6_800m), (belt, 10m, 1_450m));
        var landed = await api.Post("/api/stock/landed-costs", new
        {
            receiptId = sparesIn.Id(), postingDate = "2026-10-14", remark = "Freight from Addis Ababa",
            charges = new object[] { new { description = "Freight Addis Ababa – Adama", amount = 2_400m, basis = "Value" } },
        });
        await api.Post($"/api/stock/landed-costs/{landed.Id()}/submit");
        await Bill(bearings, "2026-10-13", "EBT-0567", poSpares.Str("number"),
            (bearing, "Ball bearing 6310", 6m, 6_800m, "2150", false), (belt, "V-belt B68", 10m, 1_450m, "2150", false));

        var poWheat3 = await Order(arsi, "2026-11-12", "2026-11-20", new { itemId = wheat, qty = 400m, rate = 6_400m, warehouseId = raw });
        await Receive(poWheat3, arsi, "2026-11-14", raw, (wheat, 250m, 6_400m)); // 150 qt still to come, not billed yet

        // ── Employees and payroll set-up ───────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Employees, salary structure, assignments and payroll profiles");
        var structure = await api.Post("/api/payroll/structures", new { companyId = id, name = "Standard staff" }); // basic, income tax, 7% and 11% pension
        var people = new Dictionary<string, Guid>();
        var staff = new (string Key, string First, string Father, string Grandfather, string Gender, string Joined, decimal Base, Guid Centre)[]
        {
            ("tesfaye", "Tesfaye", "Bekele", "Alemu", "Male", "2019-03-01", 38_000m, admin),
            ("meron", "Meron", "Girma", "Tadesse", "Female", "2020-07-15", 26_000m, admin),
            ("dawit", "Dawit", "Haile", "Mariam", "Male", "2021-01-11", 14_000m, mill),
            ("selam", "Selamawit", "Kebede", "Wolde", "Female", "2022-09-05", 12_500m, mill),
            ("yonas", "Yonas", "Abebe", "Desta", "Male", "2023-02-20", 11_000m, pastaCentre),
            ("hirut", "Hirut", "Tadesse", "Gebre", "Female", "2023-06-01", 6_500m, pastaCentre),
            ("almaz", "Almaz", "Worku", "Ayele", "Female", "2024-01-15", 6_000m, pastaCentre),
            ("abebe", "Abebe", "Kebede", "Tola", "Male", "2020-11-02", 16_000m, mill),
            ("bereket", "Bereket", "Solomon", "Assefa", "Male", "2022-04-11", 15_000m, mill),
            ("tigist", "Tigist", "Mulugeta", "Fikre", "Female", "2024-08-01", 9_000m, admin),
            ("samuel", "Samuel", "Getachew", "Lemma", "Male", "2021-05-03", 18_000m, salesCentre),
            ("kidist", "Kidist", "Alemayehu", "Bekele", "Female", "2025-03-10", 8_500m, salesCentre),
        };
        var n = 0;
        foreach (var s in staff)
        {
            n++;
            var e = await api.Post("/api/core/employees", new
            {
                companyId = id, firstName = s.First, fatherName = s.Father, grandfatherName = s.Grandfather, gender = s.Gender, dateOfJoining = s.Joined,
                tin = $"00400010{n:D2}",
            });
            people[s.Key] = e.Id();
            await api.Post($"/api/hr/employees/{e.Id()}/jobs", new
            {
                fromDate = s.Joined, designation = Jobs[s.Key].Designation, department = Jobs[s.Key].Department, location = "Adama", reason = "Hire",
            });
            await api.Post("/api/payroll/assignments", new { employeeId = e.Id(), structureId = structure.Id(), @base = s.Base, fromDate = s.Joined });
            await api.Put($"/api/payroll/employees/{e.Id()}/profile", new
            {
                paymentMethod = "BankTransfer", bankName = "Commercial Bank of Ethiopia", bankAccountNumber = $"10003{n:D8}", pensionNumber = $"POESSA-{n:D6}", costCenterId = s.Centre,
            });
        }

        if (more is not null)
        {
            await more.MastersAsync(id, structure.Id(), mill, pastaCentre, admin, salesCentre);
        }

        // ── Manufacturing: workstations, BOMs, maintenance departments ─────────────────────────────────────────────────────────────────────────
        Step("Workstations, bills of materials, maintenance departments");
        var millLine = await api.Post("/api/manufacturing/workstations", new
        {
            companyId = id, code = "MILL1", name = "Roller mill line 1", machines = 1,
            components = new object[]
            {
                new { name = "Electricity", kind = "Electricity", quantityPerHour = 180m, rate = 1.80m, unit = "kWh", accountCode = "6300", costCenterId = mill }, // credited back to Utilities
                new { name = "Operators", kind = "Labour", quantityPerHour = 2m, rate = 75m, unit = "person" },
                new { name = "Depreciation", kind = "Depreciation", quantityPerHour = 1m, rate = 350m, accountCode = "6600", costCenterId = mill },
            },
        });
        var press = await api.Post("/api/manufacturing/workstations", new
        {
            companyId = id, code = "PASTA1", name = "Pasta press and dryer", machines = 1,
            components = new object[]
            {
                new { name = "Electricity", kind = "Electricity", quantityPerHour = 120m, rate = 1.80m, unit = "kWh", accountCode = "6300", costCenterId = pastaCentre },
                new { name = "Operators", kind = "Labour", quantityPerHour = 2m, rate = 70m, unit = "person" },
                new { name = "Depreciation", kind = "Depreciation", quantityPerHour = 1m, rate = 250m },
            },
        });
        var pack = await api.Post("/api/manufacturing/workstations", new
        {
            companyId = id, code = "PACK", name = "Packing line", machines = 2,
            components = new object[] { new { name = "Packers", kind = "Labour", quantityPerHour = 3m, rate = 55m, unit = "person" } },
        });
        var flourBom = await api.Post("/api/manufacturing/boms", new
        {
            companyId = id, itemId = flour, quantity = 100m, remark = "75% extraction; bran is the by-product.",
            materials = new object[] { new { itemId = wheat, qty = 68m, rate = (decimal?)null }, new { itemId = ppBag, qty = 100m, rate = (decimal?)null } },
            operations = new object[]
            {
                new { sequence = 10, name = "Milling", workstationId = millLine.Id(), minutes = 300m },
                new { sequence = 20, name = "Bagging", workstationId = pack.Id(), minutes = 90m },
            },
            outputs = new object[] { new { itemId = bran, qty = 16m, kind = "ByProduct", rate = 1_100m } },
        });
        await api.Post($"/api/manufacturing/boms/{flourBom.Id()}/submit");
        var pastaBom = await api.Post("/api/manufacturing/boms", new
        {
            companyId = id, itemId = pasta, quantity = 100m,
            materials = new object[] { new { itemId = flour, qty = 22m, rate = (decimal?)5_000m }, new { itemId = carton, qty = 100m, rate = (decimal?)null } },
            operations = new object[]
            {
                new { sequence = 10, name = "Pressing and drying", workstationId = press.Id(), minutes = 240m },
                new { sequence = 20, name = "Packing", workstationId = pack.Id(), minutes = 120m },
            },
        });
        await api.Post($"/api/manufacturing/boms/{pastaBom.Id()}/submit");
        var mechanical = await api.Post("/api/manufacturing/maintenance-departments", new { companyId = id, code = "MECH", name = "Mechanical workshop" });
        var electrical = await api.Post("/api/manufacturing/maintenance-departments", new { companyId = id, code = "ELEC", name = "Electrical" });

        // ── Production ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Work orders with materials issued, job-card time by named operators, and production received");
        var free = new Dictionary<Guid, DateTimeOffset>(); // when each operator is free again
        var operatorFor = new Dictionary<string, Guid[]>
        {
            ["Milling"] = [people["dawit"], people["selam"]],
            ["Bagging"] = [people["hirut"], people["almaz"]],
            ["Pressing and drying"] = [people["yonas"]],
            ["Packing"] = [people["hirut"], people["almaz"]],
        };
        var orderNo = 0;

        static DateOnly Workday(DateOnly d)
        {
            while (d.DayOfWeek == DayOfWeek.Sunday || Closed.Contains(d))
            {
                d = d.AddDays(1);
            }

            return d;
        }

        // Logs a card in shifts of up to 10 hours from 06:00 (two hours of overtime a day), on working days, by one operator. Returns when it ends.
        async Task<DateTimeOffset> Work(JsonElement card, Guid employee, DateOnly from, decimal? upTo = null)
        {
            var minutes = card.GetProperty("plannedMinutes").GetDecimal();
            var forQty = card.GetProperty("forQty").GetDecimal();
            var target = upTo ?? forQty;
            var share = minutes * target / forQty;
            var start = free.TryGetValue(employee, out var f) && f > new DateTimeOffset(from.ToDateTime(new TimeOnly(6, 0)), Addis) ? f : new DateTimeOffset(from.ToDateTime(new TimeOnly(6, 0)), Addis);
            decimal done = 0m, left = share;
            while (left > 0m)
            {
                var day = Workday(DateOnly.FromDateTime(start.DateTime));
                var dayStart = new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), Addis);
                if (start < dayStart || DateOnly.FromDateTime(start.DateTime) != day)
                {
                    start = dayStart;
                }

                var dayEnd = new DateTimeOffset(day.ToDateTime(new TimeOnly(16, 0)), Addis);
                var length = Math.Min((decimal)(dayEnd - start).TotalMinutes, left);
                if (length <= 0m)
                {
                    start = new DateTimeOffset(day.AddDays(1).ToDateTime(new TimeOnly(6, 0)), Addis);
                    continue;
                }

                left -= length;
                var qty = left <= 0m ? target - done : Math.Floor(target * length / share);
                done += qty;
                var end = start.AddMinutes((double)length);
                await api.Post($"/api/manufacturing/job-cards/{card.Id()}/time-logs", new { employeeId = employee, from = start, to = end, completedQty = qty });
                start = end;
            }

            free[employee] = start;
            return start;
        }

        async Task<JsonElement> Produce(JsonElement bom, decimal qty, string plannedStart, Guid materialsFrom, decimal? finishedQty = null)
        {
            orderNo++;
            var order = await api.Post("/api/manufacturing/work-orders", new { companyId = id, bomId = bom.Id(), quantity = qty, plannedStart });
            order = await api.Post($"/api/manufacturing/work-orders/{order.Id()}/submit");
            var start = DateOnly.Parse(plannedStart, CultureInfo.InvariantCulture);
            var bomQty = bom.GetProperty("quantity").GetDecimal();
            await api.Post($"/api/manufacturing/work-orders/{order.Id()}/issue", new
            {
                date = plannedStart,
                lines = bom.GetProperty("materials").EnumerateArray().Select(m => new
                {
                    itemId = m.G("itemId"), qty = decimal.Round(m.GetProperty("qty").GetDecimal() * qty / bomQty, 3),
                    warehouseId = m.G("itemId") == flour ? fg : materialsFrom,
                }).ToArray(),
            });
            var end = new DateTimeOffset(start.ToDateTime(new TimeOnly(6, 0)), Addis);
            var cards = order.GetProperty("jobCards").EnumerateArray().OrderBy(c => c.GetProperty("sequence").GetInt32()).ThenBy(c => c.GetProperty("machine").GetInt32()).ToList();
            var bySequence = cards.GroupBy(c => c.GetProperty("sequence").GetInt32()).ToList();
            var from = start;
            foreach (var step in bySequence)
            {
                var stepEnd = end;
                var i = 0;
                foreach (var card in step)
                {
                    var crew = operatorFor[card.Str("operationName")];
                    var who = crew[(orderNo + i++) % crew.Length];
                    var part = finishedQty is { } f ? Math.Min(card.GetProperty("forQty").GetDecimal(), decimal.Floor(f * card.GetProperty("forQty").GetDecimal() / qty)) : (decimal?)null;
                    var cardEnd = await Work(card, who, from, part);
                    if (cardEnd > stepEnd)
                    {
                        stepEnd = cardEnd;
                    }
                }

                end = stepEnd;
                from = DateOnly.FromDateTime(end.DateTime);
            }

            var received = DateOnly.FromDateTime(end.DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return await api.Post($"/api/manufacturing/work-orders/{order.Id()}/receive", new { date = received, qty = finishedQty ?? qty, warehouseId = fg });
        }

        await Produce(flourBom, 300m, "2026-07-27", raw);
        await Produce(flourBom, 300m, "2026-08-10", raw);
        await Produce(pastaBom, 300m, "2026-08-17", raw);
        await Produce(flourBom, 400m, "2026-09-28", raw);
        await Produce(pastaBom, 400m, "2026-10-12", raw);
        await Produce(flourBom, 300m, "2026-10-26", raw);
        var running = await Produce(flourBom, 300m, "2026-11-16", raw, finishedQty: 150m); // half made: still in process
        var planned = await api.Post("/api/manufacturing/work-orders", new { companyId = id, bomId = pastaBom.Id(), quantity = 200m, plannedStart = "2026-11-25" }); // a draft

        // ── Selling: orders, deliveries, invoices with VAT and withholding, receipts ────────────────────────────────────────────────────────────
        Step("Sales orders, deliveries, sales invoices and customer payments");
        async Task<JsonElement> SalesOrder(Guid customer, string date, string deliveryDate, params (Guid Item, decimal Qty, decimal Rate)[] lines)
        {
            var draft = await api.Post("/api/selling/sales-orders", new
            {
                companyId = id, customerId = customer, orderDate = date, deliveryDate,
                lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, rate = l.Rate, warehouseId = fg }).ToArray(),
            });
            return await api.Post($"/api/selling/sales-orders/{draft.Id()}/submit");
        }

        async Task Deliver(JsonElement order, Guid customer, string date, params (Guid Item, decimal Qty)[] lines) =>
            await Stock(new
            {
                companyId = id, purpose = "Issue", postingDate = date, partyId = customer, reference = order.Str("number"),
                lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, sourceWarehouseId = fg }).ToArray(),
            });

        async Task<JsonElement> Sell(JsonElement order, Guid customer, string date, bool withholds, params (Guid Item, string Description, decimal Qty, decimal Rate)[] lines) =>
            await Invoice(new
            {
                kind = "Sales", companyId = id, partyId = customer, postingDate = date, orderReference = order.Str("number"), customerWithholds = withholds,
                lines = lines.Select(l => new { itemId = l.Item, description = l.Description, quantity = l.Qty, rate = l.Rate, accountCode = "4100", isService = false }).ToArray(),
            });

        var so1 = await SalesOrder(entoto, "2026-08-03", "2026-08-04", (flour, 200m, 5_600m));
        await Deliver(so1, entoto, "2026-08-04", (flour, 200m));
        var inv1 = await Sell(so1, entoto, "2026-08-04", true, (flour, "Wheat flour, 50 kg", 200m, 5_600m));
        await Pay(inv1, "2026-08-20", "Entoto CBE transfer");

        var so2 = await SalesOrder(hawassa, "2026-08-24", "2026-08-26", (flour, 250m, 5_550m));
        await Deliver(so2, hawassa, "2026-08-26", (flour, 250m));
        var inv2 = await Sell(so2, hawassa, "2026-08-26", true, (flour, "Wheat flour, 50 kg", 250m, 5_550m));
        await Pay(inv2, "2026-09-15", "HBU cheque 004512");

        var so3 = await SalesOrder(merkato, "2026-09-02", "2026-09-03", (pasta, 200m, 1_900m));
        await Deliver(so3, merkato, "2026-09-03", (pasta, 200m));
        var inv3 = await Sell(so3, merkato, "2026-09-03", false, (pasta, "Pasta, carton of 20 × 500 g", 200m, 1_900m));
        await Pay(inv3, "2026-10-02", "Cash deposit, Merkato branch", 250_000m);

        var so4 = await SalesOrder(bole, "2026-10-05", "2026-10-06", (flour, 120m, 5_700m), (pasta, 100m, 1_950m));
        await Deliver(so4, bole, "2026-10-06", (flour, 120m), (pasta, 100m));
        await Sell(so4, bole, "2026-10-06", false, (flour, "Wheat flour, 50 kg", 120m, 5_700m), (pasta, "Pasta, carton of 20 × 500 g", 100m, 1_950m)); // unpaid: overdue

        var so5 = await SalesOrder(entoto, "2026-10-20", "2026-10-21", (flour, 250m, 5_650m));
        await Deliver(so5, entoto, "2026-10-21", (flour, 250m));
        var inv5 = await Sell(so5, entoto, "2026-10-21", true, (flour, "Wheat flour, 50 kg", 250m, 5_650m));
        await Pay(inv5, "2026-11-10", "Entoto CBE transfer", 800_000m);

        var so6 = await SalesOrder(direDawa, "2026-11-11", "2026-11-20", (pasta, 250m, 1_950m));
        await Deliver(so6, direDawa, "2026-11-13", (pasta, 150m)); // 100 cartons still to deliver; not invoiced yet
        await SalesOrder(merkato, "2026-11-18", "2026-11-28", (flour, 100m, 5_700m));

        // ── Accounting: rent by Ethiopian month, electricity, bank charges, budget ─────────────────────────────────────────────────────────────
        Step("Rent by Ethiopian month, electricity bills, bank charges and the FY 2019 budget");
        await api.Post("/api/accounting/recurring", new
        {
            companyId = id, kind = "PurchaseInvoice", name = "Factory and office rent", calendar = "Ethiopian", frequency = "Monthly", dayOfMonth = 1,
            startDate = "2026-07-08", endDate = "2027-07-07", partyId = landlord, dueDays = 10,
            invoiceLines = new[] { new { description = "Rent {month}", quantity = 1m, rate = 120_000m, accountCode = "6200", isService = true, vatApplicable = true } },
        });
        var rent = await api.Post("/api/accounting/recurring/generate", new { companyId = id, asOf = "2026-11-21" });
        var rentDrafts = rent.GetProperty("created").EnumerateArray().Select(c => c.G("documentId")).ToList();
        for (var i = 0; i < rentDrafts.Count - 1; i++) // Hidar's rent stays a draft to check
        {
            var bill = await api.Post($"/api/accounting/invoices/{rentDrafts[i]}/submit");
            if (i < rentDrafts.Count - 2)
            {
                await Pay(bill, bill.Str("postingDate"), $"Rent {i + 1}");
            }
        }

        foreach (var (date, number, kwh) in new[] { ("2026-08-08", "APD-08-4471", 41_000m), ("2026-09-08", "APD-09-4502", 43_500m), ("2026-10-08", "APD-10-4533", 47_200m), ("2026-11-08", "APD-11-4561", 45_800m) })
        {
            var bill = await Bill(power, date, number, null, (null, $"Electricity, {kwh:N0} kWh", 1m, decimal.Round(kwh * 1.80m, 2), "6300", true));
            if (date != "2026-11-08")
            {
                await Pay(bill, DateOnly.Parse(date, CultureInfo.InvariantCulture).AddDays(12).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), number);
            }
        }

        foreach (var date in new[] { "2026-07-31", "2026-08-31", "2026-09-30", "2026-10-31" })
        {
            var journal = await api.Post("/api/accounting/journals", new
            {
                companyId = id, postingDate = date, remark = "Bank service charges",
                lines = new object[] { new { accountCode = "6400", debit = 350m, credit = 0m, costCenterId = (Guid?)admin }, new { accountCode = bank, debit = 0m, credit = 350m, costCenterId = (Guid?)null } },
            });
            await api.Post($"/api/accounting/journals/{journal.Id()}/submit");
        }

        var budget = await api.Post("/api/accounting/budgets", new { companyId = id, name = "Approved budget FY 2019", inYear = "2026-11-21" });
        await api.Put($"/api/accounting/budgets/{budget.Id()}/lines", new
        {
            lines = new object[]
            {
                new { accountCode = "4100", annual = 48_000_000m },
                new { accountCode = "6200", annual = 1_440_000m },
                new { accountCode = "6300", costCenterId = (Guid?)mill, months = MillElectricity },
                new { accountCode = "6400", annual = 4_200m },
            },
        });

        // ── Cash ───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Cash counters: factory-gate sales and petty cash");
        await api.Put($"/api/cash/companies/{id}/settings", new { enableAutoRequest = true, minimumBalance = 2_000m, targetBalance = 10_000m });
        var counter = await api.Post("/api/cash/cashiers", new { companyId = id, code = "GATE", name = "Factory gate sales", type = "SalesCashier" });
        var petty = await api.Post("/api/cash/cashiers", new { companyId = id, code = "PETTY", name = "Petty cash, head office", type = "PettyCashier", autoTopUp = true });
        await api.Post("/api/cash/transactions", new { cashierId = counter.Id(), kind = "Receipt", amount = 18_500m, counterAccountCode = "4100", description = "Bran sold at the gate", date = "2026-11-03" });
        await api.Post("/api/cash/transactions", new { cashierId = counter.Id(), kind = "Receipt", amount = 11_000m, counterAccountCode = "4100", description = "Bran sold at the gate", date = "2026-11-17" });
        await api.Post("/api/cash/transfers", new { fromCashierId = counter.Id(), toCashierId = petty.Id(), amount = 8_000m, date = "2026-11-04" });
        await api.Post("/api/cash/transactions", new { cashierId = petty.Id(), kind = "Payment", amount = 1_200m, counterAccountCode = "6900", description = "Tea and coffee for the office", date = "2026-11-05" });
        await api.Post("/api/cash/transactions", new { cashierId = petty.Id(), kind = "Payment", amount = 850m, counterAccountCode = "6900", description = "Courier to the revenue office", date = "2026-11-12" });

        // ── HR ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Leave for FY 2019, leave applications and attendance; guarantees for the sales cashier and one Samuel gives a bank");
        await api.Post("/api/hr/leave-allocations", new { companyId = id, fiscalYear = 2019 });
        async Task Leave(string who, string type, string from, string to, bool approve = true)
        {
            var leave = await api.Post("/api/hr/leave-applications", new { employeeId = people[who], type, fromDate = from, toDate = to });
            if (approve)
            {
                await api.Post($"/api/hr/leave-applications/{leave.Id()}/approve");
            }
        }

        await Leave("dawit", "Sick", "2026-09-15", "2026-09-16");
        await Leave("meron", "Annual", "2026-10-19", "2026-10-23");
        await Leave("samuel", "Annual", "2026-11-02", "2026-11-04");
        await Leave("kidist", "Annual", "2026-12-07", "2026-12-11", approve: false); // waiting for approval
        await api.Put("/api/hr/attendance", new { employeeId = people["tigist"], date = "2026-10-28", status = "Absent" });
        await api.Put("/api/hr/attendance", new { employeeId = people["yonas"], date = "2026-11-04", status = "HalfDay" });

        // Kidist takes cash in sales: a guarantor stands for her with a house as collateral, witnessed by Samuel. Samuel stands as guarantor for his brother's loan.
        var deed = await api.Post("/api/hr/collateral-types", new { companyId = id, type = new { name = "House title deed" } });
        await api.Post("/api/hr/collateral-types", new { companyId = id, type = new { name = "Vehicle libre" } });
        var kidistGuarantor = await api.Post("/api/hr/guarantees", new
        {
            employeeId = people["kidist"], kind = "OfEmployee", date = "2025-03-10",
            guarantor = new
            {
                fullName = "Alemayehu Bekele Demisse", dateOfBirth = "1968-05-14", subCity = "Kolfe Keranio", woreda = "11", houseNumber = "0457", phone = "0911234567",
                placeOfWork = "Ethiopian Electric Utility", monthlyIncome = 21_000m,
            },
            collateralTypeId = deed.Id(), collateralValue = 3_200_000m, collateralDescription = "Kolfe Keranio woreda 11, house 0457, title deed 12/4567",
            witnesses = new[] { new { employeeId = people["samuel"] } },
        });
        await api.Post($"/api/hr/guarantees/{kidistGuarantor.Id()}/submit");
        var samuelForBrother = await api.Post("/api/hr/guarantees", new
        {
            employeeId = people["samuel"], kind = "ForOthers", date = "2026-10-06", beneficiary = "Commercial Bank of Ethiopia, Merkato branch",
            guaranteedPerson = "Henok Getachew Lemma", amount = 250_000m, remark = "Salary guarantee for a three-year business loan",
        });
        await api.Post($"/api/hr/guarantees/{samuelForBrother.Id()}/submit");

        // ── Payroll: Meskerem, then Tikimt with overtime, piece work and an allowance ──────────────────────────────────────────────────────────
        Step("Payroll: Meskerem 2019; Tikimt 2019 with overtime and piece work from job cards");
        async Task Run(string start, string end)
        {
            var run = await api.Post("/api/payroll/runs", new { companyId = id, periodStart = start, periodEnd = end });
            await api.Post($"/api/payroll/runs/{run.Id()}/generate");
            await api.Post($"/api/payroll/runs/{run.Id()}/submit");
        }

        var meskel = await api.Post("/api/payroll/additional-salaries", new
        {
            companyId = id, payrollDate = "2026-10-10", component = "Meskel allowance", abbreviation = "MESK", type = "Earning", isTaxable = true,
            lines = people.Values.Select(e => new { employeeId = e, amount = 1_000m, note = (string?)null }).ToArray(), remark = "Holiday allowance for Meskel",
        });
        await api.Post($"/api/payroll/additional-salaries/{meskel.Id()}/submit");
        await Run("2026-09-11", "2026-10-10");

        // From Tikimt, Dawit takes 3,000 of his net pay in cash for his family in the village; the rest still goes to his account.
        var cashPart = await api.Post("/api/payroll/distributions", new
        {
            employeeId = people["dawit"], effectiveFrom = "2026-10-11", effectiveTo = "2027-07-07", cashAmount = 3_000m, reason = "Sends money to his family in the village",
        });
        await api.Post($"/api/payroll/distributions/{cashPart.Id()}/approve");

        var overtime = await api.Get($"/api/payroll/overtime/suggest?companyId={id}&from=2026-10-11&to=2026-11-09");
        if (overtime.GetArrayLength() > 0)
        {
            var sheet = await api.Post("/api/payroll/overtime", new
            {
                companyId = id, payrollDate = "2026-11-09", remark = "Tikimt 2019, from job cards",
                lines = overtime.EnumerateArray().Select(l => new { employeeId = l.G("employeeId"), date = l.Str("date"), kind = l.Str("kind"), hours = l.GetProperty("hours").GetDecimal(), source = l.Str("source") }).ToArray(),
            });
            await api.Post($"/api/payroll/overtime/{sheet.Id()}/submit");
        }

        await api.Post("/api/payroll/piece-rates", new { companyId = id, operation = "Bagging", uom = "bag", rate = 1.50m });
        await api.Post("/api/payroll/piece-rates", new { companyId = id, operation = "Packing", uom = "ctn", rate = 2.00m });
        var piecework = await api.Get($"/api/payroll/piecework/suggest?companyId={id}&from=2026-10-11&to=2026-11-09");
        if (piecework.GetProperty("lines").GetArrayLength() > 0)
        {
            var sheet = await api.Post("/api/payroll/piecework", new
            {
                companyId = id, payrollDate = "2026-11-09", remark = "Tikimt 2019, packers",
                lines = piecework.GetProperty("lines").EnumerateArray().Select(l => new
                {
                    employeeId = l.G("employeeId"), date = l.Str("date"), operation = l.Str("operation"), quantity = l.GetProperty("quantity").GetDecimal(), source = l.Str("source"),
                }).ToArray(),
            });
            await api.Post($"/api/payroll/piecework/{sheet.Id()}/submit");
        }

        await Run("2026-10-11", "2026-11-09");
        var loan = await api.Post("/api/payroll/loans", new
        {
            companyId = id, employeeId = people["selam"], kind = "Loan", component = "Salary advance", abbreviation = (string?)null, principal = 12_000m, instalment = 2_000m,
            startMonth = "2026-11-10",
        });
        await api.Post($"/api/payroll/loans/{loan.Id()}/submit");

        // ── Maintenance ────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Maintenance: breakdowns with labour and spare parts, a preventive plan, one machine still down");
        async Task<JsonElement> Request(string date, string type, string priority, Guid workstation, Guid department, string description, DateTimeOffset? down) =>
            await api.Post("/api/manufacturing/maintenance", new
            {
                companyId = id, requestDate = date, type, priority, workstationId = workstation, departmentId = department, description, downFrom = down,
            });

        var stop1 = new DateTimeOffset(2026, 10, 14, 9, 30, 0, Addis);
        var mr1 = await Request("2026-10-14", "Breakdown", "Urgent", millLine.Id(), mechanical.Id(), "Break roll bearing overheating; mill stopped.", stop1);
        await api.Post($"/api/manufacturing/maintenance/{mr1.Id()}/labour", new { employeeId = people["abebe"], date = "2026-10-14", hours = 5m, note = "Replaced the bearing" });
        await api.Post($"/api/manufacturing/maintenance/{mr1.Id()}/parts", new { date = "2026-10-14", warehouseId = spares, parts = new[] { new { itemId = bearing, qty = 2m } } });
        await api.Post($"/api/manufacturing/maintenance/{mr1.Id()}/complete", new { downTo = stop1.AddHours(5.5), note = "Running; check alignment at the next service." });

        var stop2 = new DateTimeOffset(2026, 11, 3, 14, 0, 0, Addis);
        var mr2 = await Request("2026-11-03", "Breakdown", "High", press.Id(), electrical.Id(), "Dryer fan motor tripping.", stop2);
        await api.Post($"/api/manufacturing/maintenance/{mr2.Id()}/labour", new { employeeId = people["bereket"], date = "2026-11-03", hours = 3m, note = "Overload relay replaced" });
        await api.Post($"/api/manufacturing/maintenance/{mr2.Id()}/complete", new { downTo = stop2.AddHours(3), note = "Motor current normal." });

        var plan = await api.Post("/api/manufacturing/maintenance-plans", new
        {
            companyId = id, name = "Roller mill gearbox service", workstationId = millLine.Id(), departmentId = mechanical.Id(), type = "Preventive", priority = "Normal",
            work = "Change gearbox oil; check roll bearings, belts and alignment.", everyDays = 90, everyRunningHours = 150m, startDate = "2026-07-08",
        });
        var raised = await api.Post($"/api/manufacturing/maintenance-plans/raise?companyId={id}&planId={plan.Id()}");
        foreach (var r in raised.EnumerateArray())
        {
            var service = new DateTimeOffset(2026, 11, 8, 7, 0, 0, Addis); // a Sunday: no production lost
            await api.Post($"/api/manufacturing/maintenance/{r.Id()}/labour", new { employeeId = people["abebe"], date = "2026-11-08", hours = 6m, note = (string?)null });
            await api.Post($"/api/manufacturing/maintenance/{r.Id()}/parts", new { date = "2026-11-08", warehouseId = spares, parts = new[] { new { itemId = belt, qty = 2m } } });
            await api.Post($"/api/manufacturing/maintenance/{r.Id()}/complete", new { downTo = service.AddHours(6), note = "Serviced." });
        }

        await api.Post("/api/manufacturing/maintenance-plans", new
        {
            companyId = id, name = "Annual overhaul, packing line", workstationId = pack.Id(), departmentId = mechanical.Id(), type = "Overhaul", priority = "High",
            work = "Strip, clean and inspect both packing machines; replace worn parts.", everyDays = 365, startDate = "2026-07-08",
        });
        await Request("2026-11-20", "Breakdown", "Urgent", pack.Id(), electrical.Id(), "Packing machine 2: sealing heater not heating.", new DateTimeOffset(2026, 11, 20, 10, 15, 0, Addis));

        // ── Fixed assets: the register behind the opening 1500 and 1590, depreciation Hamle–Tikimt, the old pickup sold ─────────────────────────
        Step("Fixed assets: register, depreciation Hamle–Tikimt 2019, the old pickup sold");
        async Task<Guid> Category(string code, string name, int life, string taxClass) =>
            (await api.Post("/api/assets/categories", new { companyId = id, category = new { code, name, method = "StraightLine", usefulLifeMonths = life, taxClass } })).Id();
        var buildings = await Category("BLDG", "Buildings", 480, "BuildingsAndStructures");
        var plant = await Category("PLANT", "Plant and machinery", 180, "OtherBusinessAssets");
        var vehicles = await Category("VEH", "Vehicles", 96, "OtherBusinessAssets");
        var computers = await Category("IT", "Computers and servers", 48, "ComputersAndSoftware");
        async Task<JsonElement> Asset(string description, Guid category, string inUse, decimal cost, decimal opening, string? tag = null, string? location = null,
            string? custodian = null, decimal residual = 0m, Guid? parent = null)
        {
            var draft = await api.Post("/api/assets/assets", new
            {
                companyId = id, description, categoryId = category, availableForUse = inUse, cost, residualValue = residual, openingAccumulatedDepreciation = opening,
                tagNumber = tag, location, custodian, parentAssetId = parent, purchaseReference = "Opening register",
            });
            return await api.Post($"/api/assets/assets/{draft.Id()}/submit");
        }

        await Asset("Factory and warehouse building, Adama", buildings, "2018-07-08", 11_300_000m, 2_260_000m, "AFC-B-001", "Adama industrial zone");
        var rollerMill = await Asset("Roller mill line, 120 t/day", plant, "2020-07-07", 6_000_000m, 2_400_000m, "AFC-P-001", "Flour mill", "Mill supervisor");
        await Asset("Main drive motor, 55 kW (roller mill)", plant, "2020-07-07", 500_000m, 200_000m, "AFC-P-001-M", "Flour mill", "Mill supervisor", parent: rollerMill.Id());
        await Asset("Pasta press and dryer line", plant, "2022-07-08", 2_200_000m, 586_666.67m, "AFC-P-002", "Pasta plant", "Pasta supervisor");
        await Asset("Isuzu FSR truck, 3-45678 AA", vehicles, "2023-07-08", 1_000_000m, 375_000m, "AFC-V-002", "Main depot", "Transport section");
        await Asset("Computers, servers and network", computers, "2024-07-08", 300_000m, 150_000m, "AFC-IT-001", "Head office", "IT officer");
        var pickup = await Asset("Toyota Hilux pickup, 3-21123 AA (2018)", vehicles, "2018-07-08", 700_000m, 650_000m, "AFC-V-001", "Main depot", "Transport section", residual: 50_000m);
        foreach (var month in new[] { "2026-07-20", "2026-08-20", "2026-09-20" })
        {
            await api.Post("/api/assets/depreciation", new { companyId = id, date = month });
        }

        await api.Post($"/api/assets/assets/{pickup.Id()}/dispose", new
        {
            date = "2026-10-20", method = "Sale", proceeds = 120_000m, proceedsAccountCode = bank, reason = "Sold by auction to the highest bidder",
        });
        await api.Post("/api/assets/depreciation", new { companyId = id, date = "2026-10-20" }); // Tikimt; Hidar is still to post

        // ── Restaurant: the mill's lounge at the gate, open to staff and the public ──
        Step("Restaurant: the mill lounge, its tables, stations and menu with fasting dishes");
        string[] services = ["DineIn", "Takeaway"];
        var lounge = await api.Post("/api/restaurant/outlets", new
        {
            companyId = id,
            outlet = new
            {
                code = "LOUNGE", name = "Mill Lounge", address = "Factory gate", services, dayStartsAt = "05:00:00", serviceChargePercent = 10m,
                pricesIncludeCharges = false, fastingRule = "ShowFastingFirst", isActive = true,
            },
        });
        object Tables(string prefix, int count, int seats) =>
            Enumerable.Range(0, count).Select(i => new { name = $"{prefix}{i + 1}", seats, shape = "Square", x = i % 6 * 2, y = i / 6 * 2 }).ToArray();
        await api.Put($"/api/restaurant/outlets/{lounge.Id()}/floor", new
        {
            rooms = new[] { new { name = "Hall", tables = Tables("", 8, 4) }, new { name = "Terrace", tables = Tables("T", 4, 6) } },
        });
        string[] hotDrinks = ["Hot drinks"];
        await api.Put($"/api/restaurant/outlets/{lounge.Id()}/stations", new
        {
            stations = new[]
            {
                new { id = lounge.GetProperty("stations")[0].GetProperty("id").GetGuid(), name = "Kitchen", isDefault = true, itemGroups = Array.Empty<string>() },
                new { id = Guid.Empty, name = "Buna", isDefault = false, itemGroups = hotDrinks },
            },
        });
        var lines = new List<object>();
        foreach (var (code, name, amharic, section, price, fasting) in new[]
        {
            ("M-DORO", "Doro wot", "ዶሮ ወጥ", "Wot", 450m, false), ("M-KEYWOT", "Key wot", "ቀይ ወጥ", "Wot", 320m, false), ("M-TIBS", "Beef tibs", "የበሬ ጥብስ", "Wot", 380m, false),
            ("M-SHIRO", "Shiro", "ሽሮ", "Yetsom", 160m, true), ("M-MISIR", "Misir wot", "ምስር ወጥ", "Yetsom", 170m, true), ("M-BEYAYNET", "Beyaynetu", "በያይነቱ", "Yetsom", 220m, true),
            ("M-BUNA", "Coffee", "ቡና", "Hot drinks", 30m, true), ("M-SHAY", "Tea", "ሻይ", "Hot drinks", 20m, true), ("M-MACCHIATO", "Macchiato", "ማኪያቶ", "Hot drinks", 45m, false),
        })
        {
            lines.Add(new { itemId = await Item(code, name, "pcs", stock: false, group: section == "Hot drinks" ? section : "Meals"), amharicName = amharic, section, price, isFasting = fasting, packaging = section == "Hot drinks" ? 5m : 15m });
        }

        var injera = new[] { new { name = "Extra injera", amharicName = "ተጨማሪ እንጀራ", price = 20m } };
        var strong = new[] { new { name = "Extra strong", amharicName = "ጠንካራ", price = 10m } };
        var menu = await api.Post("/api/restaurant/menus", new { companyId = id, name = "Main menu" });
        await api.Put($"/api/restaurant/menus/{menu.Id()}/contents", new
        {
            sections = new[]
            {
                new { name = "Wot", amharicName = "ወጥና ጥብስ", addOns = injera }, new { name = "Yetsom", amharicName = "የጾም", addOns = injera },
                new { name = "Hot drinks", amharicName = "ትኩስ መጠጦች", addOns = strong },
            },
            lines,
        });
        await api.Put($"/api/restaurant/outlets/{lounge.Id()}/menus", new { menuId = menu.Id() });

        // Its store, and recipes for the hot drinks and shiro; the other dishes still need theirs.
        var kitchen = await Warehouse("LOUNGE", "Lounge store");
        var (beans, sugar, shiroFlour, injeraPiece, cup) = (await Item("COFFEE", "Coffee beans, roasted", "kg", group: "Ingredients"), await Item("SUGAR", "Sugar", "kg", group: "Ingredients"),
            await Item("SHIROFLOUR", "Shiro flour", "kg", group: "Ingredients"), await Item("INJERA", "Injera", "pcs", group: "Ingredients"), await Item("CUP", "Paper cup", "pcs", group: "Packaging"));
        var bought = await api.Post("/api/stock/entries", new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-20", counterAccountCode = "2150", remark = "Lounge supplies",
            lines = new[] { (beans, 10m, 620m), (sugar, 25m, 115m), (shiroFlour, 12m, 190m), (injeraPiece, 120m, 18m), (cup, 300m, 2.5m) }
                .Select(l => new { itemId = l.Item1, qty = l.Item2, rate = l.Item3, targetWarehouseId = kitchen }).ToArray(),
        });
        await api.Post($"/api/stock/entries/{bought.Id()}/submit");
        await api.Put($"/api/restaurant/outlets/{lounge.Id()}/store", new { warehouseId = kitchen });

        // A shift is open, with guests at a table and one order to take away.
        lounge = await api.Get($"/api/restaurant/outlets/{lounge.Id()}");
        var offered = (await api.Get($"/api/restaurant/outlets/{lounge.Id()}/menu?service=DineIn")).GetProperty("dishes").EnumerateArray().ToDictionary(d => d.Str("itemCode"), d => d.G("itemId"));
        Task Recipe(string dish, decimal yield, params (Guid Item, decimal Quantity, bool TakeawayOnly)[] ingredients) => api.Put($"/api/restaurant/recipes/{offered[dish]}", new
        {
            companyId = id, yield, ingredients = ingredients.Select(i => new { itemId = i.Item, quantity = i.Quantity, takeawayOnly = i.TakeawayOnly }).ToArray(),
        });
        await Recipe("M-BUNA", 100m, (beans, 1.2m, false), (sugar, 1m, false), (cup, 100m, true));
        await Recipe("M-SHIRO", 10m, (shiroFlour, 0.8m, false), (injeraPiece, 20m, false));
        await api.Post("/api/restaurant/shifts", new { outletId = lounge.Id(), openingFloat = 1_500m });
        string[] extra = ["Extra injera"];
        var table = await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = lounge.Id(), service = "DineIn", tableIds = new[] { lounge.GetProperty("rooms")[0].GetProperty("tables")[2].Id() },
            guest = new { guests = 3 },
            dishes = new object[] { new { itemId = offered["M-BEYAYNET"], quantity = 2m, addOns = extra }, new { itemId = offered["M-TIBS"], quantity = 1m, note = "Well done" }, new { itemId = offered["M-BUNA"], quantity = 3m } },
        });
        await api.Put($"/api/restaurant/orders/{table.Id()}/tickets/{table.GetProperty("tickets")[0].Id()}", new { status = "Preparing" }); // the kitchen has begun
        await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = lounge.Id(), service = "Takeaway", guest = new { guests = 1, name = "Hana" },
            dishes = new object[] { new { itemId = offered["M-SHIRO"], quantity = 2m } },
        });

        // And two coffees, paid with Telebirr.
        var coffees = await api.Post("/api/restaurant/orders", new
        {
            id = Guid.CreateVersion7(), outletId = lounge.Id(), service = "Takeaway", guest = new { guests = 1 },
            dishes = new object[] { new { itemId = offered["M-BUNA"], quantity = 2m } },
        });
        await api.Post("/api/restaurant/bills", new
        {
            id = Guid.CreateVersion7(), orderId = coffees.Id(), fiscalReceiptNumber = "00004512",
            payments = new[] { new { method = "Telebirr", amount = coffees.GetProperty("total").GetDecimal(), transactionNumber = "DEMO4K7Q21" } },
        });

        // ── Material requests ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
        Step("Material requests: V-belts issued in part, bearings to buy, cartons awaiting approval; mechanical maintenance's supply plan for the year");
        async Task<JsonElement> Requisition(object body, bool approve)
        {
            var draft = await api.Post("/api/stock/material-requests", body);
            var sent = await api.Post($"/api/stock/material-requests/{draft.Id()}/submit");
            return approve ? await api.Post($"/api/stock/material-requests/{draft.Id()}/approve") : sent;
        }

        var belts = await Requisition(new
        {
            companyId = id, type = "Issue", date = "2026-11-16", requiredBy = "2026-11-18", department = "Mechanical maintenance", warehouseId = spares,
            lines = new[] { new { itemId = belt, qty = 4m } }, remark = "Belts for the packing line overhaul",
        }, approve: true);
        await Stock(new
        {
            companyId = id, purpose = "Issue", postingDate = "2026-11-17", materialRequestId = belts.Id(), remark = "Issued against the requisition", counterAccountCode = "6500",
            lines = new[] { new { itemId = belt, qty = 2m, sourceWarehouseId = spares } },
        }); // 2 still to issue
        await Requisition(new
        {
            companyId = id, type = "Purchase", date = "2026-11-18", requiredBy = "2026-11-30", department = "Mechanical maintenance", warehouseId = spares,
            lines = new[] { new { itemId = bearing, qty = 6m } }, remark = "Bearings at reorder level",
        }, approve: true); // approved, waiting for the buyer
        await Requisition(new
        {
            companyId = id, type = "Purchase", date = "2026-11-20", requiredBy = "2026-12-10", department = "Pasta plant", warehouseId = raw,
            lines = new[] { new { itemId = carton, qty = 3_000m } }, remark = "Cartons for the Dire Dawa order and December",
        }, approve: false); // awaiting approval

        // Mechanical maintenance's supply plan for the year, prepared in Sene: the four belts asked for already pass the three planned.
        var supplyPlan = await api.Post("/api/stock/supply-plans", new
        {
            companyId = id, date = "2026-06-25", inYear = "2026-07-08", department = "Mechanical maintenance", remark = "Two planned overhauls of the roller mills",
            lines = new object[] { new { itemId = bearing, qty = 12m, estimatedRate = 4_800m }, new { itemId = belt, qty = 3m, estimatedRate = 650m } },
        });
        await api.Post($"/api/stock/supply-plans/{supplyPlan.Id()}/submit");

        // ── Transfers through transit: flour and pasta trucked to the Addis depot; one load counted with damage, one still on the road ─────────
        Step("Transfers through transit: a load to the Addis depot received with torn bags and missing cartons, another still on the road");
        async Task<JsonElement> Dispatch(string date, string remark, params (Guid Item, decimal Qty)[] lines) => await Stock(new
        {
            companyId = id, purpose = "Transfer", postingDate = date, remark,
            lines = lines.Select(l => new { itemId = l.Item, qty = l.Qty, sourceWarehouseId = fg, targetWarehouseId = onTheRoad, finalWarehouseId = addis }).ToArray(),
        });
        var load1 = await Dispatch("2026-11-18", "Truck 3-A24517, driver Kebede Alemu", (flour, 200m), (pasta, 120m));
        var count = await api.Post("/api/stock/transfer-receipts", new
        {
            dispatchId = load1.Id(), date = "2026-11-19", rejectsWarehouseId = rejects, writeOffAccountCode = "1290",
            remark = "Driver signed for the two missing cartons; claim lodged with the transporter",
            lines = new object[]
            {
                new { lineIndex = 0, receivedQty = 196m, rejectedQty = 4m, reason = "Damaged", remark = "Bags torn, wet from the rain" },
                new { lineIndex = 1, receivedQty = 118m, rejectedQty = 2m, reason = "Missing", remark = "Not on the truck" },
            },
        });
        await api.Post($"/api/stock/transfer-receipts/{count.Id()}/submit");
        var load2 = await Dispatch("2026-11-21", "Truck 3-B11802, driver Tesfaye Bekele", (flour, 150m), (pasta, 60m)); // still on the road

        // The trucks: hired from a transporter at 2.50 birr per quintal per km over the 99 km Adama–Addis road (bags 50 kg, cartons 10 kg).
        var selam = await Party("Selam Transport PLC", "Supplier", "0040000109", "VAT-0040000109", phone: "+251 22 111 2233");
        await api.Put("/api/buying/transport/routes", new { companyId = id, fromWarehouseId = fg, toWarehouseId = addis, distanceKm = 99m });
        async Task<JsonElement> Truck(JsonElement load, string date, decimal quintals, string plate, string driver) => await api.Post(
            $"/api/buying/transport/orders/{(await api.Post("/api/buying/transport/orders", new
            {
                companyId = id, date, transporterId = selam, fromWarehouseId = fg, toWarehouseId = addis, ratePerQuintalKm = 2.5m, quintals,
                dispatchReference = load.Str("number"), plateNumber = plate, driverName = driver,
            })).Id()}/submit");
        var trip1 = await Truck(load1, "2026-11-18", 112m, "3-A24517", "Kebede Alemu"); // 100 qt of flour + 12 qt of pasta: 27,720 birr
        await api.Post($"/api/buying/transport/orders/{trip1.Id()}/deliver", new { date = "2026-11-19" });
        var freight = await api.Post("/api/accounting/invoices", new
        {
            kind = "Purchase", companyId = id, partyId = selam, postingDate = "2026-11-20", supplierInvoiceNumber = "ST-2019-0412",
            lines = new object[] { new { description = $"Freight {trip1.Str("number")}, truck 3-A24517: 112 qt × 99 km × 2.50", quantity = 1, rate = 27_720m, accountCode = "6450", isService = true } },
        });
        await api.Post($"/api/buying/transport/orders/{trip1.Id()}/bill", new { invoiceId = freight.Id() });
        await api.Post($"/api/accounting/invoices/{freight.Id()}/submit");
        await Truck(load2, "2026-11-21", 81m, "3-B11802", "Tesfaye Bekele"); // on the road

        // ── Tenders: packaging awarded (two envelopes; the cheapest bid failed technically), bearings still being scored ─────────────────────
        Step("Tenders: packaging for Tahsas–Megabit awarded, bearings for the roller mill in evaluation");
        var kality = await Party("Kality Plastic Factory", "Supplier", "0040000106", "VAT-0040000106");
        var hawassaPack = await Party("Hawassa Packaging Industry", "Supplier", "0040000107", "VAT-0040000107");
        var merkatoSpares = await Party("Merkato Spare Parts", "Supplier", "0040000108", "VAT-0040000108");

        async Task<JsonElement> Tender(object body)
        {
            var draft = await api.Post("/api/buying/tenders", body);
            return await api.Post($"/api/buying/tenders/{draft.Id()}/publish");
        }

        // A supplier buys (collects) the bid document at the factory-gate cashier, then bids.
        var documentReceipt = 0;
        async Task<JsonElement> Bid(JsonElement tender, Guid supplier, string date, decimal[] unitPrices, Dictionary<string, string> offered)
        {
            var paid = tender.GetProperty("bidDocumentPrice").GetDecimal() > 0m;
            await api.Post($"/api/buying/tenders/{tender.Id()}/documents",
                new { supplierId = supplier, date, receiptNumber = $"CR-BD-{++documentReceipt:000}", accountCode = paid ? "1110" : null });
            return await api.Post($"/api/buying/tenders/{tender.Id()}/bids", new { supplierId = supplier, submittedOn = date, unitPrices, offeredSpecs = offered });
        }

        async Task<JsonElement> Score(JsonElement tender, Guid supplier, Dictionary<string, decimal> points)
        {
            var bid = tender.GetProperty("bids").EnumerateArray().Single(b => b.G("supplierId") == supplier);
            return await api.Put($"/api/buying/tenders/{tender.Id()}/bids/{bid.Id()}/score", new { points });
        }

        // The standard specifications procurement keeps for packaging; the next packaging tender fills its criteria from them.
        await api.Put("/api/buying/specifications", new
        {
            companyId = id, itemId = ppBag, components = new object[]
            {
                new { component = "Bag strength", recommendedSpec = "Passes a 50 kg drop test from 1.2 m", meritPoints = 30m },
                new { component = "Fabric weight", recommendedSpec = "At least 80 g/m², laminated against moisture", meritPoints = 20m },
                new { component = "Print quality", recommendedSpec = "Four colours, the Abay logo sharp", meritPoints = 20m },
            },
        });
        await api.Put("/api/buying/specifications", new
        {
            companyId = id, itemId = carton, components = new object[]
            {
                new { component = "Board", recommendedSpec = "Three-ply corrugated, food grade", meritPoints = 25m },
                new { component = "Print quality", recommendedSpec = "Two colours, the Abay logo sharp", meritPoints = 15m },
            },
        });

        var packagingTender = await Tender(new
        {
            companyId = id, title = "Woven PP bags and pasta cartons for Tahsas–Megabit", date = "2026-10-25", closingDate = "2026-11-05",
            technicalWeight = 70m, priceWeight = 30m, minimumTechnicalScore = 60m, twoEnvelope = true, bidType = "TechnicalAndCommercial", bidDocumentPrice = 500m,
            lines = new[] { new { itemId = ppBag, qty = 20_000m }, new { itemId = carton, qty = 10_000m } },
            criteria = new[]
            {
                new { name = "Print quality", recommendedSpec = "Four colours, the Abay logo sharp", meritPoints = 30m },
                new { name = "Bag strength", recommendedSpec = "Passes a 50 kg drop test from 1.2 m", meritPoints = 30m },
                new { name = "Delivery", recommendedSpec = "First half within three weeks of the order", meritPoints = 20m },
                new { name = "Experience", recommendedSpec = "Has supplied food factories", meritPoints = 20m },
            },
        });
        await Bid(packagingTender, packaging, "2026-11-03", [46m, 39m],
            new() { ["Print quality"] = "Four colours, sample attached", ["Bag strength"] = "Lab report: passes at 1.5 m", ["Delivery"] = "Two weeks", ["Experience"] = "Supplies us today" });
        await Bid(packagingTender, kality, "2026-11-04", [44m, 37m],
            new() { ["Print quality"] = "Three colours", ["Bag strength"] = "Passes at 1.2 m", ["Delivery"] = "Three weeks", ["Experience"] = "Two flour mills" });
        packagingTender = await Bid(packagingTender, hawassaPack, "2026-11-05", [40m, 33m],
            new() { ["Print quality"] = "Two colours", ["Bag strength"] = "No test report", ["Delivery"] = "Five weeks", ["Experience"] = "New on the market" });
        packagingTender = await api.Post($"/api/buying/tenders/{packagingTender.Id()}/close-bidding");
        packagingTender = await Score(packagingTender, packaging, new() { ["Print quality"] = 27m, ["Bag strength"] = 28m, ["Delivery"] = 16m, ["Experience"] = 18m }); // 89%
        packagingTender = await Score(packagingTender, kality, new() { ["Print quality"] = 20m, ["Bag strength"] = 24m, ["Delivery"] = 14m, ["Experience"] = 14m });      // 72%
        await Score(packagingTender, hawassaPack, new() { ["Print quality"] = 15m, ["Bag strength"] = 10m, ["Delivery"] = 8m, ["Experience"] = 10m });                     // 43%: out
        await api.Post($"/api/buying/tenders/{packagingTender.Id()}/award", // the winner's draft purchase order, dated the day the demo is loaded
            new { requiredBy = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(21), warehouseId = raw });

        var bearingTender = await Tender(new
        {
            companyId = id, title = "Ball bearings 6310 for the roller mill", date = "2026-11-12", closingDate = "2026-11-19",
            technicalWeight = 60m, priceWeight = 40m, minimumTechnicalScore = 65m, twoEnvelope = false,
            lines = new[] { new { itemId = bearing, qty = 12m } },
            criteria = new[]
            {
                new { name = "Brand", recommendedSpec = "SKF, FAG or NSK with a certificate of origin", meritPoints = 50m },
                new { name = "Warranty", recommendedSpec = "At least one year", meritPoints = 30m },
                new { name = "Delivery", recommendedSpec = "Within ten days", meritPoints = 20m },
            },
        });
        await Bid(bearingTender, bearings, "2026-11-17", [6_900m], new() { ["Brand"] = "SKF, certificate attached", ["Warranty"] = "One year", ["Delivery"] = "From stock" });
        bearingTender = await Bid(bearingTender, merkatoSpares, "2026-11-19", [5_200m], new() { ["Brand"] = "Unbranded, made in China", ["Warranty"] = "Six months", ["Delivery"] = "Five days" });
        bearingTender = await api.Post($"/api/buying/tenders/{bearingTender.Id()}/close-bidding");
        await Score(bearingTender, bearings, new() { ["Brand"] = 48m, ["Warranty"] = 25m, ["Delivery"] = 20m }); // Merkato Spare Parts still to score

        if (more is not null)
        {
            await more.DocumentsAsync(new DemoContext(id, bank, structure.Id(), mill, pastaCentre, admin, salesCentre, wheat, flour, pasta, bran, ppBag, carton, bearing, belt,
                raw, fg, spares, addis, rejects, onTheRoad, flourBom.Id(), pastaBom.Id(), millLine.Id(), press.Id(), pack.Id(), mechanical.Id(), electrical.Id(),
                counter.Id(), petty.Id(), buildings, plant, vehicles, computers, deed.Id()));
        }

        // ── VAT: Hamle to Tikimt 2019 closed, the first three paid; Tikimt's due by the end of Hidar ─────────────────────────────────────────────
        Step("VAT closing Hamle–Tikimt 2019; a month with VAT to pay is paid to the Ministry of Revenue");
        var vatPaid = new Dictionary<string, (string Date, string Receipt)>
        {
            ["2026-07-20"] = ("2026-08-28", "MoR receipt 0012451"), ["2026-08-20"] = ("2026-10-05", "MoR receipt 0013108"), ["2026-09-20"] = ("2026-11-06", "MoR receipt 0013977"),
        };
        foreach (var month in new[] { "2026-07-20", "2026-08-20", "2026-09-20", "2026-10-20" })
        {
            var closing = await api.Post("/api/accounting/vat-closings", new { companyId = id, date = month });
            if (vatPaid.TryGetValue(month, out var paid) && closing.GetProperty("payable").GetDecimal() > 0m)
            {
                await api.Post($"/api/accounting/vat-closings/{closing.Id()}/pay", new { postingDate = paid.Date, bankAccountCode = bank, reference = paid.Receipt });
            }
        }

        var report = more is null ? string.Empty : $"{Environment.NewLine}Volume (at least {DemoVolume.Target} of each):{Environment.NewLine}{more.Report()}{Environment.NewLine}";
        return report + $"Loaded \"Abay Food Complex PLC\" ({Abbreviation}): 12 employees, 14 parties, 9 items, {orderNo} work orders (one in process: {running.Str("number")}, one draft: {planned.Str("number")}), " +
               "6 sales orders, 4 purchase orders, rent and electricity, a budget, two payroll months (Meskerem and Tikimt 2019), maintenance, " +
               "a fixed asset register depreciated to Tikimt, 3 material requests, 2 tenders (one awarded), loads to the Addis depot through transit with their transport orders, and VAT closed to Tikimt.";
    }
}
