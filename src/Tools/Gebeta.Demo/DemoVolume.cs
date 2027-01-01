#pragma warning disable CA1861, CA1859 // demo data: arrays written once per call, read once
using System.Globalization;
using System.Text.Json;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Demo;

/// <summary>What the base demo made that the volume phase builds on.</summary>
internal sealed record DemoContext(
    Guid Company, string Bank, Guid Structure, Guid Mill, Guid Pasta, Guid Admin, Guid Sales,
    Guid Wheat, Guid Flour, Guid PastaItem, Guid Bran, Guid PpBag, Guid Carton, Guid Bearing, Guid Belt,
    Guid Raw, Guid Fg, Guid Spares, Guid Addis, Guid Rejects, Guid Transit,
    Guid FlourBom, Guid PastaBom, Guid MillLine, Guid Press, Guid Pack, Guid Mechanical, Guid Electrical,
    Guid Counter, Guid Petty, Guid Buildings, Guid Plant, Guid Vehicles, Guid Computers, Guid Deed);

/// <summary>
/// The volume phase of the demo (<c>--volume</c>): at least 100 records of every kind a person lists in the app, through the API like the rest, so every
/// number, check and posting is the system's own. Masters (employees on the salary scale, items, customers, suppliers) come right after the base employees, so
/// the payroll months and leave include them; the documents come before VAT is closed, dated Hamle–Hidar 2019. A refused call is counted and reported, not fatal.
/// </summary>
internal sealed class DemoVolume(Api api, TextWriter log)
{
    public const int Target = 100;

    private static readonly string[] MaleNames =
    [
        "Abebe", "Alemu", "Bekele", "Biruk", "Dawit", "Elias", "Ermias", "Fikru", "Getachew", "Girma", "Habtamu", "Henok", "Kebede", "Kidus", "Lemma", "Mekonnen",
        "Mesfin", "Mulugeta", "Nahom", "Robel", "Samuel", "Solomon", "Tadesse", "Tamirat", "Tesfaye", "Tewodros", "Wondimu", "Yared", "Yohannes", "Yonas", "Zerihun", "Amanuel",
    ];

    private static readonly string[] FemaleNames =
    [
        "Almaz", "Aster", "Betelhem", "Bethlehem", "Eden", "Eleni", "Feven", "Genet", "Hana", "Helen", "Hirut", "Kalkidan", "Kidist", "Lidya", "Mahlet", "Mekdes",
        "Meron", "Mihret", "Rahel", "Ruth", "Saba", "Selam", "Senait", "Tigist", "Tsion", "Yeshi", "Yodit", "Zenebech", "Zewditu", "Hiwot", "Liya", "Netsanet",
    ];

    private static readonly string[] FatherNames =
    [
        "Abera", "Alemayehu", "Asfaw", "Ayele", "Bekele", "Belay", "Demissie", "Desta", "Gebre", "Gebremedhin", "Haile", "Kassa", "Lemma", "Mengistu", "Negash", "Tadesse",
        "Tefera", "Tesfaye", "Wolde", "Worku", "Yilma", "Zewde", "Mamo", "Shiferaw", "Getahun", "Abebe", "Tilahun", "Gizaw", "Ayana", "Dinku", "Fikre", "Hailu",
    ];

    private static readonly string[] Towns =
        ["Adama", "Addis Ababa", "Bishoftu", "Mojo", "Hawassa", "Dire Dawa", "Bahir Dar", "Gondar", "Mekelle", "Jimma", "Dessie", "Shashemene", "Assela", "Debre Birhan", "Harar", "Nekemte"];

    private static readonly string[] Departments =
    [
        "Mechanical maintenance", "Electrical maintenance", "Flour mill", "Pasta plant", "Packing", "Quality control", "Stores", "Transport", "Finance", "Human resources",
        "Sales", "Purchasing", "Security", "Canteen", "ICT", "Laboratory", "Boiler house", "Warehouse Addis", "Administration", "Planning",
    ];

    private readonly Random rng = new(2019);
    private readonly Dictionary<string, (int Ok, int Failed)> counts = new(StringComparer.Ordinal);
    private readonly List<(DateOnly Date, string Description, string Reference, decimal Amount)> bankMoves = [];

    public List<Guid> Employees { get; } = [];
    public List<Guid> Suppliers { get; } = [];
    public List<Guid> Customers { get; } = [];
    public List<Guid> Items { get; } = [];
    private readonly Dictionary<Guid, (decimal Base, string Name)> pay = [];
    private readonly Dictionary<Guid, (string Designation, string Department)> jobOf = [];

    private T Pick<T>(IReadOnlyList<T> list) => list[rng.Next(list.Count)];

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateOnly Day(int offset) => new DateOnly(2026, 7, 13).AddDays(offset);

    /// <summary>Stock is never posted on a future date; the demo's documents stop here.</summary>
    private static readonly DateOnly LastStockDay = new(2026, 11, 25);

    /// <summary>The end of Tikimt 2019, to which the base demo closes VAT.</summary>
    private static readonly DateOnly VatClosedTo = new(2026, 11, 9);

    private static DateOnly NotSunday(DateOnly d) => d.DayOfWeek == DayOfWeek.Sunday ? d.AddDays(1) : d;

    /// <summary>Runs one call for a feature; a refusal is counted and its first messages shown.</summary>
    private async Task<JsonElement?> Try(string feature, Func<Task<JsonElement>> call, bool count = true)
    {
        var (ok, failed) = counts.GetValueOrDefault(feature);
        try
        {
            var result = await call();
            if (count)
            {
                counts[feature] = (ok + 1, failed);
            }

            return result;
        }
        catch (InvalidOperationException ex)
        {
            counts[feature] = (ok, failed + 1);
            if (failed < 3)
            {
                log.WriteLine($"    ! {feature}: {ex.Message[..Math.Min(ex.Message.Length, 400)]}");
            }

            return null;
        }
    }

    public string Report() =>
        string.Join(Environment.NewLine, counts.OrderBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => $"  {(c.Value.Ok >= Target ? "✓" : "·")} {c.Key,-40} {c.Value.Ok,5}{(c.Value.Failed > 0 ? $"  ({c.Value.Failed} refused)" : string.Empty)}"));

    // ─────────────────────────────────────────────────────────────────────────── masters ───────────────────────────────────────────────────────────────────────

    /// <summary>The salary scale, 250 more employees placed on it, 100 items, 100 suppliers and 100 customers.</summary>
    public async Task MastersAsync(Guid company, Guid structure, Guid mill, Guid pasta, Guid admin, Guid sales)
    {
        var c = (Company: company, Structure: structure, Mill: mill, Pasta: pasta, Admin: admin, Sales: sales);
        log.WriteLine("• Volume: salary scale, 250 employees, 100 items, 100 suppliers and 100 customers");
        var grades = new List<(Guid Id, decimal Start)>();
        string[] roman = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII"];
        string[] titles = ["Labourer", "Guard", "Helper", "Machine operator", "Senior operator", "Technician", "Clerk", "Senior technician", "Supervisor", "Officer", "Senior officer", "Manager"];
        for (var g = 0; g < roman.Length; g++)
        {
            var start = decimal.Round(3_200m * (decimal)Math.Pow(1.25, g) / 10m, 0) * 10m;
            var steps = Enumerable.Range(0, 10).Select(s => decimal.Round(start * (1m + 0.04m * s), 0)).ToArray();
            var grade = await Try("Payroll: salary grades", () => api.Post("/api/payroll/salary-grades",
                new { companyId = c.Company, grade = new { code = roman[g], name = titles[g], rank = g + 1, steps } }));
            if (grade is { } x)
            {
                grades.Add((x.Id(), start));
            }
        }

        Guid[] centres = [c.Mill, c.Pasta, c.Admin, c.Sales];
        string[] banks = ["Commercial Bank of Ethiopia", "Awash Bank", "Dashen Bank", "Bank of Abyssinia", "Cooperative Bank of Oromia", "Wegagen Bank"];
        for (var i = 0; i < 250; i++)
        {
            var female = i % 2 == 1;
            var first = female ? FemaleNames[i % FemaleNames.Length] : MaleNames[i % MaleNames.Length];
            var father = FatherNames[(i * 7 + 3) % FatherNames.Length];
            var grandfather = FatherNames[(i * 11 + 5) % FatherNames.Length];
            var joined = new DateOnly(2014, 9, 11).AddDays(rng.Next(0, 4_200));
            var e = await Try("Core: employees", () => api.Post("/api/core/employees", new
            {
                companyId = c.Company, firstName = first, fatherName = father, grandfatherName = grandfather, gender = female ? "Female" : "Male", dateOfJoining = D(joined),
                tin = $"0042{i:D6}",
            }));
            if (e is not { } emp)
            {
                continue;
            }

            Employees.Add(emp.Id());
            jobOf[emp.Id()] = (titles[0], Departments[i % Departments.Length]);
            var gradeIndex = Math.Min(grades.Count - 1, (int)Math.Floor(Math.Pow(rng.NextDouble(), 1.6) * grades.Count));
            var step = 1 + rng.Next(0, 6);
            var assigned = await Try("Payroll: salary assignments", () => api.Post("/api/payroll/assignments",
                new { employeeId = emp.Id(), structureId = c.Structure, fromDate = D(joined), gradeId = grades[gradeIndex].Id, step }));
            if (assigned is { } a)
            {
                pay[emp.Id()] = (a.GetProperty("base").GetDecimal(), $"{first} {father}");
            }

            // The job on hiring: the grade's title in one of the departments.
            await Try("HR: job records", () => api.Post($"/api/hr/employees/{emp.Id()}/jobs", new
            {
                fromDate = D(joined), designation = titles[gradeIndex], department = Departments[i % Departments.Length], location = i % 9 == 0 ? "Addis Ababa depot" : "Adama",
                reason = "Hire",
            }));

            await Try("Payroll: payroll profiles", () => api.Put($"/api/payroll/employees/{emp.Id()}/profile", new
            {
                paymentMethod = i % 25 == 0 ? "Cash" : "BankTransfer", bankName = banks[i % banks.Length], bankAccountNumber = $"2000{i:D9}", pensionNumber = $"POESSA-V{i:D5}",
                costCenterId = centres[i % centres.Length],
            }));
        }

        string[] groups = ["Spare parts", "Packaging", "Consumables", "Laboratory", "Raw materials", "Office supplies", "Electrical", "Safety"];
        string[] nouns =
        [
            "Ball bearing", "Roller bearing", "V-belt", "Oil seal", "Gear oil", "Grease", "Sieve cloth", "Fuse", "Contactor", "Cable", "Gloves", "Helmet", "Overall", "Detergent",
            "Printer paper", "Toner", "Label roll", "Stretch film", "Sack thread", "Lab reagent", "Filter", "Pulley", "Coupling", "Chain", "Motor brush", "Lamp", "Valve", "Hose",
        ];
        for (var i = 0; i < 100; i++)
        {
            var noun = nouns[i % nouns.Length];
            var it = await Try("Core: items", () => api.Post("/api/core/items", new
            {
                companyId = c.Company, code = $"V{i + 1:D3}", name = $"{noun} {(i / nouns.Length) switch { 0 => "type A", 1 => "type B", 2 => "type C", _ => "type D" }} #{i + 1}",
                uom = noun is "Gear oil" or "Grease" or "Detergent" ? "ltr" : "pcs", isStockItem = true, group = groups[i % groups.Length],
            }));
            if (it is { } item)
            {
                Items.Add(item.Id());
            }
        }

        string[] supplierKinds = ["Trading PLC", "Industrial Supplies", "Engineering PLC", "Import and Export", "General Trading", "Packaging PLC", "Chemicals PLC", "Spare Parts"];
        string[] customerKinds = ["Bakery", "Wholesale Traders", "Supermarket", "Consumers' Cooperative", "Distributors PLC", "Hotel", "University Cafeteria", "Retail Shop"];
        for (var i = 0; i < 100; i++)
        {
            var town = Towns[i % Towns.Length];
            var s = await Try("Core: suppliers", () => api.Post("/api/core/parties", new
            {
                companyId = c.Company, name = $"{town} {supplierKinds[i % supplierKinds.Length]} {i + 1}", type = "Supplier", tin = $"0043{i:D6}",
                vatRegistrationNumber = i % 5 == 0 ? null : $"VAT-0043{i:D6}", phone = $"+251 9{rng.Next(10, 99)} {rng.Next(100, 999)} {rng.Next(1000, 9999)}",
            }));
            if (s is { } sup)
            {
                Suppliers.Add(sup.Id());
            }

            var cu = await Try("Core: customers", () => api.Post("/api/core/parties", new
            {
                companyId = c.Company, name = $"{town} {customerKinds[i % customerKinds.Length]} {i + 1}", type = "Customer", tin = $"0044{i:D6}",
                vatRegistrationNumber = i % 4 == 0 ? null : $"VAT-0044{i:D6}", creditLimit = 400_000m + 50_000m * (i % 20),
            }));
            if (cu is { } cust)
            {
                Customers.Add(cust.Id());
            }
        }
    }

    // ───────────────────────────────────────────────────────────────── documents (before VAT closing) ──────────────────────────────────────────────────────

    public async Task DocumentsAsync(DemoContext c)
    {
        await BuyingAsync(c);
        await ProductionAsync(c);
        await SellingAsync(c);
        await StockAsync(c);
        await AccountingAsync(c);
        await CashAsync(c);
        await AssetsAsync(c);
        await MaintenanceAsync(c);
        await HrAsync(c);
        await PayrollAsync(c);
        await BankStatementAsync(c);
        await QuotationsAsync(c);
    }

    private async Task<JsonElement?> Submit(string feature, string path, object body, string? submitPath = null)
    {
        var draft = await Try(feature, () => api.Post(path, body), count: false);
        if (draft is not { } d)
        {
            return null;
        }

        return await Try(feature, () => api.Post($"{submitPath ?? path}/{d.Id()}/submit"));
    }

    private async Task BuyingAsync(DemoContext c)
    {
        log.WriteLine("• Volume: purchase orders, receipts, bills and payments; agreements; specifications; tenders; letters of credit");

        // The first ten orders stock the mill and the packing line for the volume production.
        for (var i = 0; i < 120; i++)
        {
            var date = i < 10 ? Day(i % 5) : NotSunday(Day(5 + (i - 10) * 115 / 110));
            var supplier = Suppliers[i % Suppliers.Count];
            object[] lines = i switch
            {
                < 5 => [new { itemId = c.Wheat, qty = 900m, rate = 6_450m, warehouseId = c.Raw }],
                < 8 => [new { itemId = c.PpBag, qty = 5_000m, rate = 46m, warehouseId = c.Raw }],
                < 10 => [new { itemId = c.Carton, qty = 2_000m, rate = 38m, warehouseId = c.Raw }],
                _ => [new { itemId = Items[i % Items.Count], qty = (decimal)rng.Next(5, 60), rate = (decimal)rng.Next(80, 4_000), warehouseId = c.Spares },
                      new { itemId = Items[(i + 37) % Items.Count], qty = (decimal)rng.Next(2, 30), rate = (decimal)rng.Next(150, 2_500), warehouseId = c.Spares }],
            };
            var po = await Submit("Buying: purchase orders", "/api/buying/purchase-orders",
                new { companyId = c.Company, supplierId = supplier, orderDate = D(date), requiredBy = D(date.AddDays(5)), lines });
            if (po is not { } order || i % 10 == 9)
            {
                continue; // one in ten not yet received
            }

            var received = NotSunday(date.AddDays(2));
            var receipt = await Submit("Stock: receipts", "/api/stock/entries", new
            {
                companyId = c.Company, purpose = "Receipt", postingDate = D(received), partyId = supplier, reference = order.Str("number"),
                lines = order.GetProperty("lines").EnumerateArray().Select(l => new
                {
                    itemId = l.G("itemId"), qty = l.GetProperty("qty").GetDecimal(), rate = l.GetProperty("rate").GetDecimal(), targetWarehouseId = l.G("warehouseId"),
                }).ToArray(),
            });
            if (receipt is { } r)
            {
                await Submit("Stock: landed costs", "/api/stock/landed-costs", new
                {
                    receiptId = r.Id(), postingDate = D(received.AddDays(1)), remark = "Freight to Adama",
                    charges = new object[] { new { description = "Freight", amount = (decimal)rng.Next(800, 9_000), basis = "Value" } },
                });
            }

            if (i % 10 == 8)
            {
                continue; // received, not yet billed
            }

            var bill = await Submit("Accounting: purchase invoices", "/api/accounting/invoices", new
            {
                kind = "Purchase", companyId = c.Company, partyId = supplier, postingDate = D(received.AddDays(1)), supplierInvoiceNumber = $"SUP-{i + 1:D4}",
                orderReference = order.Str("number"),
                lines = order.GetProperty("lines").EnumerateArray().Select(l => new
                {
                    itemId = l.G("itemId"), description = "As ordered", quantity = l.GetProperty("qty").GetDecimal(), rate = l.GetProperty("rate").GetDecimal(), accountCode = "2150",
                    isService = false,
                }).ToArray(),
            });
            if (bill is { } b && i % 4 != 3)
            {
                await PayAsync(c, b, received.AddDays(10 + i % 20), $"CBE TT {7_800_000 + i}");
            }
        }

        // Blanket agreements, one with each supplier.
        for (var i = 0; i < 100; i++)
        {
            var from = Day(i % 60);
            await Submit("Buying: agreements", "/api/buying/agreements", new
            {
                companyId = c.Company, supplierId = Suppliers[i], agreementDate = D(from), validFrom = D(from), validTo = D(from.AddYears(1).AddDays(-1)),
                amountLimit = 200_000m + 25_000m * (i % 12), lines = new[] { new { itemId = Items[i], rate = (decimal)rng.Next(100, 3_000) } },
            });
        }

        // A standard specification for each volume item.
        for (var i = 0; i < 100; i++)
        {
            await Try("Buying: specification templates", () => api.Put("/api/buying/specifications", new
            {
                companyId = c.Company, itemId = Items[i], components = new object[]
                {
                    new { component = "Brand and origin", recommendedSpec = "Known brand with a certificate of origin", meritPoints = 40m },
                    new { component = "Warranty", recommendedSpec = "At least six months", meritPoints = 30m },
                    new { component = "Delivery", recommendedSpec = "Within two weeks of the order", meritPoints = 30m },
                },
            }));
        }

        // Tenders: all published; most with two bids, then closed, scored and some awarded.
        for (var i = 0; i < 105; i++)
        {
            var date = NotSunday(Day(10 + i));
            var t = await Try("Buying: tenders", () => api.Post("/api/buying/tenders", new
            {
                companyId = c.Company, title = $"Supply of {(i % 2 == 0 ? "spare parts" : "consumables")}, lot {i + 1}", date = D(date), closingDate = D(date.AddDays(7)),
                technicalWeight = 70m, priceWeight = 30m, minimumTechnicalScore = 50m, twoEnvelope = false,
                lines = new[] { new { itemId = Items[i % Items.Count], qty = (decimal)rng.Next(10, 200) } },
                criteria = new[]
                {
                    new { name = "Quality", recommendedSpec = "Meets the standard specification", meritPoints = 60m },
                    new { name = "Delivery", recommendedSpec = "Within two weeks", meritPoints = 40m },
                },
            }), count: false);
            if (t is not { } tender)
            {
                continue;
            }

            var published = await Try("Buying: tenders", () => api.Post($"/api/buying/tenders/{tender.Id()}/publish"));
            if (published is not { } p || i % 5 == 4)
            {
                continue; // still open for bids
            }

            JsonElement current = p;
            for (var b = 0; b < 2; b++)
            {
                var bidder = Suppliers[(i * 3 + b * 17) % Suppliers.Count];
                await Try("Buying: tender documents", () => api.Post($"/api/buying/tenders/{tender.Id()}/documents",
                    new { supplierId = bidder, date = D(date.AddDays(1)), receiptNumber = $"BD-{i + 1:D3}-{b + 1}", accountCode = (string?)null }));
                var bid = await Try("Buying: tender bids", () => api.Post($"/api/buying/tenders/{tender.Id()}/bids", new
                {
                    supplierId = bidder, submittedOn = D(date.AddDays(3 + b)), unitPrices = new[] { (decimal)rng.Next(200, 3_000) },
                    offeredSpecs = new Dictionary<string, string> { ["Quality"] = b == 0 ? "Original brand" : "Equivalent brand", ["Delivery"] = $"{7 + b * 5} days" },
                }));
                if (bid is { } x)
                {
                    current = x;
                }
            }

            if (i % 5 == 3)
            {
                continue; // bids in, not yet closed
            }

            var closed = await Try("Buying: tenders closed", () => api.Post($"/api/buying/tenders/{tender.Id()}/close-bidding"));
            if (closed is not { } cl)
            {
                continue;
            }

            foreach (var bid in cl.GetProperty("bids").EnumerateArray())
            {
                await Try("Buying: tender scores", () => api.Put($"/api/buying/tenders/{tender.Id()}/bids/{bid.Id()}/score",
                    new { points = new Dictionary<string, decimal> { ["Quality"] = rng.Next(35, 60), ["Delivery"] = rng.Next(20, 40) } }));
            }

            if (i % 5 == 0)
            {
                await Try("Buying: tenders awarded", () => api.Post($"/api/buying/tenders/{tender.Id()}/award", new { requiredBy = "2026-12-31", warehouseId = c.Spares }));
            }
        }

        // Letters of credit for imported machinery spares.
        var company = await api.Get($"/api/core/companies/{c.Company}");
        await Try("Core: company is importer", () => api.Put($"/api/core/companies/{c.Company}", new
        {
            name = company.Str("name"), vatRegistrationNumber = company.Str("vatRegistrationNumber"), tradeLicenseNumber = company.Str("tradeLicenseNumber"), isImporter = true,
        }));
        string[] foreign = ["Bühler AG (Switzerland)", "Ocrim S.p.A. (Italy)", "Satake Corporation (Japan)", "Shandong Machinery Co. (China)", "Alapala Makina (Turkey)"];
        var exporters = new List<Guid>();
        foreach (var name in foreign)
        {
            if (await Try("Core: suppliers", () => api.Post("/api/core/parties", new { companyId = c.Company, name, type = "Supplier" })) is { } f)
            {
                exporters.Add(f.Id());
            }
        }

        string[] costKinds = ["Margin", "BankCharges", "Freight", "Insurance", "CustomsDuty", "ImportVat", "CustomsWithholding", "InlandTransport"];
        for (var i = 0; i < 105 && exporters.Count > 0; i++)
        {
            var date = NotSunday(Day(i));
            var exporter = exporters[i % exporters.Count];
            var item = Items[(i * 13) % Items.Count];
            var qty = (decimal)rng.Next(2, 20);
            var usd = (decimal)rng.Next(800, 9_000);
            var po = await Submit("Buying: import orders", "/api/buying/purchase-orders", new
            {
                companyId = c.Company, supplierId = exporter, orderDate = D(date), requiredBy = D(date.AddDays(60)),
                lines = new[] { new { itemId = item, qty, rate = decimal.Round(usd * 57.5m, 2), warehouseId = c.Spares } },
            });
            if (po is not { } order)
            {
                continue;
            }

            var lc = await Try("Buying: letters of credit", () => api.Post("/api/buying/letters-of-credit", new
            {
                number = $"CBE/LC/2019/{1_000 + i}", orderId = order.Id(), bank = i % 3 == 0 ? "Awash Bank" : "Commercial Bank of Ethiopia", openingDate = D(date.AddDays(1)),
                expiryDate = D(date.AddDays(120)), currency = "USD", foreignAmount = usd * qty, exchangeRate = 57.5m,
            }));
            if (lc is not { } letter)
            {
                continue;
            }

            var costs = 2 + i % 5;
            for (var k = 0; k < costs; k++)
            {
                var kind = costKinds[k];

                // Import VAT and customs withholding touch VAT; the base demo closes VAT to Tikimt, and Buying's journals reach Accounting after that.
                var costDate = date.AddDays(2 + k * 5);
                if (kind is "ImportVat" or "CustomsWithholding" && costDate <= VatClosedTo)
                {
                    costDate = VatClosedTo.AddDays(3);
                }

                await Try("Buying: LC costs", () => api.Post($"/api/buying/letters-of-credit/{letter.Id()}/costs", new
                {
                    date = D(costDate), kind, amount = decimal.Round(usd * qty * 57.5m * (kind == "Margin" ? 0.1m : 0.02m), 2), paidFromAccountCode = c.Bank,
                    reference = $"{kind} {i + 1}",
                }));
            }

            if (i % 5 < 2)
            {
                var arrived = date.AddDays(45) > LastStockDay ? LastStockDay : date.AddDays(45);
                var receipt = await Submit("Stock: receipts", "/api/stock/entries", new
                {
                    companyId = c.Company, purpose = "Receipt", postingDate = D(arrived), partyId = exporter, reference = order.Str("number"),
                    lines = new[] { new { itemId = item, qty, rate = decimal.Round(usd * 57.5m, 2), targetWarehouseId = c.Spares } },
                });
                if (receipt is { } r)
                {
                    await Try("Buying: LCs closed", () => api.Post($"/api/buying/letters-of-credit/{letter.Id()}/close", new { receiptId = r.Id(), date = D(arrived) }));
                }
            }
        }
    }

    private async Task PayAsync(DemoContext c, JsonElement invoice, DateOnly date, string reference, decimal? amount = null, bool receipt = false)
    {
        var due = amount ?? invoice.GetProperty("payableAmount").GetDecimal();
        if (due <= 0m)
        {
            return;
        }

        var paid = await Try(receipt ? "Accounting: receipts from customers" : "Accounting: payments to suppliers", () => api.Post("/api/accounting/payments", new
        {
            invoiceId = invoice.Id(), amount = due, postingDate = D(date), reference, bankAccountCode = c.Bank,
        }));
        if (paid is not null)
        {
            bankMoves.Add((date.AddDays(rng.Next(0, 3)), reference, reference, receipt ? due : -due));
        }
    }

    private async Task ProductionAsync(DemoContext c)
    {
        log.WriteLine("• Volume: 100 work orders with materials, job-card time and production received");
        var operators = Employees.Take(80).ToList();
        for (var k = 0; k < 100; k++)
        {
            var pastaOrder = k % 10 >= 7;
            var date = NotSunday(Day(12 + k * 7 / 10));
            var qty = 50m;
            var wo = await Try("Manufacturing: work orders", () => api.Post("/api/manufacturing/work-orders",
                new { companyId = c.Company, bomId = pastaOrder ? c.PastaBom : c.FlourBom, quantity = qty, plannedStart = D(date) }), count: false);
            if (wo is not { } draft)
            {
                continue;
            }

            var order = await Try("Manufacturing: work orders", () => api.Post($"/api/manufacturing/work-orders/{draft.Id()}/submit"));
            if (order is not { } o)
            {
                continue;
            }

            object[] materials = pastaOrder
                ? [new { itemId = c.Flour, qty = 11m, warehouseId = c.Fg }, new { itemId = c.Carton, qty = 50m, warehouseId = c.Raw }]
                : [new { itemId = c.Wheat, qty = 34m, warehouseId = c.Raw }, new { itemId = c.PpBag, qty = 50m, warehouseId = c.Raw }];
            await Try("Manufacturing: materials issued", () => api.Post($"/api/manufacturing/work-orders/{o.Id()}/issue", new { date = D(date), lines = materials }));

            var start = new DateTimeOffset(date.ToDateTime(new TimeOnly(6, 0)), TimeSpan.FromHours(3)).AddMinutes(k % 2 * 300);
            var i = 0;
            foreach (var card in o.GetProperty("jobCards").EnumerateArray().OrderBy(x => x.GetProperty("sequence").GetInt32()).ThenBy(x => x.GetProperty("machine").GetInt32()))
            {
                var minutes = (double)card.GetProperty("plannedMinutes").GetDecimal();
                var who = operators[(k * 3 + i++) % operators.Count];
                var end = start.AddMinutes(minutes);
                await Try("Manufacturing: job-card time logs", () => api.Post($"/api/manufacturing/job-cards/{card.Id()}/time-logs",
                    new { employeeId = who, from = start, to = end, completedQty = card.GetProperty("forQty").GetDecimal() }));
                start = end;
            }

            if (k % 20 != 19)
            {
                await Try("Manufacturing: production received", () => api.Post($"/api/manufacturing/work-orders/{o.Id()}/receive",
                    new { date = D(DateOnly.FromDateTime(start.DateTime)), qty, warehouseId = c.Fg }));
            }
        }
    }

    private async Task SellingAsync(DemoContext c)
    {
        log.WriteLine("• Volume: 125 sales orders, deliveries, sales invoices and receipts");
        for (var i = 0; i < 125; i++)
        {
            var date = NotSunday(Day(40 + i * 80 / 125));
            var customer = Customers[i % Customers.Count];
            var flour = i % 3 != 2;
            var (item, qty, rate, description) = flour ? (c.Flour, (decimal)rng.Next(5, 20), 5_600m + 50m * (i % 4), "Wheat flour, 50 kg")
                : (c.PastaItem, (decimal)rng.Next(5, 15), 1_900m + 25m * (i % 3), "Pasta, carton of 20 × 500 g");
            var so = await Submit("Selling: sales orders", "/api/selling/sales-orders", new
            {
                companyId = c.Company, customerId = customer, orderDate = D(date), deliveryDate = D(date.AddDays(1)),
                lines = new[] { new { itemId = item, qty, rate, warehouseId = c.Fg } },
            });
            if (so is not { } order || i % 10 == 9)
            {
                continue; // one in ten waiting for delivery
            }

            var delivered = await Submit("Stock: deliveries", "/api/stock/entries", new
            {
                companyId = c.Company, purpose = "Issue", postingDate = D(date.AddDays(1)), partyId = customer, reference = order.Str("number"),
                lines = new[] { new { itemId = item, qty, sourceWarehouseId = c.Fg } },
            });
            if (delivered is null || i % 10 == 8)
            {
                continue;
            }

            var invoice = await Submit("Accounting: sales invoices", "/api/accounting/invoices", new
            {
                kind = "Sales", companyId = c.Company, partyId = customer, postingDate = D(date.AddDays(1)), orderReference = order.Str("number"), customerWithholds = i % 3 == 0,
                lines = new[] { new { itemId = item, description, quantity = qty, rate, accountCode = "4100", isService = false } },
            });
            if (invoice is { } inv && i % 5 != 4)
            {
                await PayAsync(c, inv, date.AddDays(5 + i % 25), $"Receipt {i + 1:D4}", receipt: true);
            }
        }
    }

    private async Task StockAsync(DemoContext c)
    {
        log.WriteLine("• Volume: material requests, supply plans, loads through transit with transfer receipts and transport orders");
        string[] types = ["Issue", "Purchase", "Transfer"];
        for (var i = 0; i < 110; i++)
        {
            var date = NotSunday(Day(20 + i));
            var type = types[i % 3];
            var draft = await Try("Stock: material requests", () => api.Post("/api/stock/material-requests", new
            {
                companyId = c.Company, type, date = D(date), requiredBy = D(date.AddDays(7)), department = Departments[i % Departments.Length],
                warehouseId = type == "Transfer" ? c.Addis : c.Spares, sourceWarehouseId = type == "Transfer" ? c.Spares : (Guid?)null,
                lines = new[] { new { itemId = Items[i % Items.Count], qty = (decimal)rng.Next(1, 8) } }, remark = $"Request {i + 1}",
            }), count: false);
            if (draft is not { } d)
            {
                continue;
            }

            await Try("Stock: material requests", () => api.Post($"/api/stock/material-requests/{d.Id()}/submit"));
            if (i % 4 != 3)
            {
                await Try("Stock: material requests approved", () => api.Post($"/api/stock/material-requests/{d.Id()}/approve"));
            }
        }

        // Supply plans: each department's plan for five fiscal years (2017–2021 E.C.).
        var n = 0;
        foreach (var year in new[] { 2024, 2025, 2026, 2027, 2028, 2029 })
        {
            foreach (var department in Departments.Where(d => year != 2026 || d != "Mechanical maintenance")) // the base demo has that one
            {
                n++;
                var plan = await Try("Stock: supply plans", () => api.Post("/api/stock/supply-plans", new
                {
                    companyId = c.Company, date = D(new DateOnly(year, 6, 20)), inYear = D(new DateOnly(year, 7, 10)), department, remark = $"Annual plan {year - 7}/{year - 6}",
                    lines = Enumerable.Range(0, 3).Select(k => new { itemId = Items[(n * 3 + k) % Items.Count], qty = (decimal)rng.Next(5, 80), estimatedRate = (decimal)rng.Next(100, 3_000) }).ToArray(),
                }));
                if (plan is { } p && year <= 2026)
                {
                    await Try("Stock: supply plans approved", () => api.Post($"/api/stock/supply-plans/{p.Id()}/submit"));
                }
            }
        }

        // Loads to the Addis depot through transit, each with its truck.
        var transporters = Suppliers.Skip(90).Take(10).ToList();
        await Try("Buying: transport routes", () => api.Put("/api/buying/transport/routes", new { companyId = c.Company, fromWarehouseId = c.Fg, toWarehouseId = c.Addis, distanceKm = 99m }));
        for (var i = 0; i < 118; i++)
        {
            var date = NotSunday(Day(45 + i * 70 / 118));
            var flourQty = (decimal)rng.Next(5, 15);
            var pastaQty = (decimal)rng.Next(2, 8);
            var load = await Submit("Stock: transfers through transit", "/api/stock/entries", new
            {
                companyId = c.Company, purpose = "Transfer", postingDate = D(date), remark = $"Load {i + 1} to Addis",
                lines = new object[]
                {
                    new { itemId = c.Flour, qty = flourQty, sourceWarehouseId = c.Fg, targetWarehouseId = c.Transit, finalWarehouseId = c.Addis },
                    new { itemId = c.PastaItem, qty = pastaQty, sourceWarehouseId = c.Fg, targetWarehouseId = c.Transit, finalWarehouseId = c.Addis },
                },
            });
            if (load is not { } l)
            {
                continue;
            }

            var truck = await Submit("Buying: transport orders", "/api/buying/transport/orders", new
            {
                companyId = c.Company, date = D(date), transporterId = transporters[i % transporters.Count], fromWarehouseId = c.Fg, toWarehouseId = c.Addis,
                ratePerQuintalKm = 2.5m, quintals = flourQty * 0.5m + pastaQty * 0.1m, dispatchReference = l.Str("number"), plateNumber = $"3-A{20_000 + i}", driverName = Pick(MaleNames),
            }, "/api/buying/transport/orders");
            if (i % 10 == 9)
            {
                continue; // still on the road
            }

            var damaged = i % 6 == 0 ? 1m : 0m;
            var count = await Try("Stock: transfer receipts", () => api.Post("/api/stock/transfer-receipts", new
            {
                dispatchId = l.Id(), date = D(date.AddDays(1)), rejectsWarehouseId = c.Rejects, writeOffAccountCode = "1290",
                lines = new object[]
                {
                    new { lineIndex = 0, receivedQty = flourQty - damaged, rejectedQty = damaged, reason = damaged > 0 ? "Damaged" : null, remark = damaged > 0 ? "Bag torn" : null },
                    new { lineIndex = 1, receivedQty = pastaQty, rejectedQty = 0m, reason = (string?)null, remark = (string?)null },
                },
            }), count: false);
            if (count is { } cr)
            {
                await Try("Stock: transfer receipts", () => api.Post($"/api/stock/transfer-receipts/{cr.Id()}/submit"));
            }

            if (truck is { } t)
            {
                await Try("Buying: transport orders delivered", () => api.Post($"/api/buying/transport/orders/{t.Id()}/deliver", new { date = D(date.AddDays(1)) }));
            }
        }
    }

    private async Task AccountingAsync(DemoContext c)
    {
        log.WriteLine("• Volume: journals, service bills, purchase vouchers");
        string[] expenses = ["6900", "6450", "6500", "6700", "6300"];
        string[] remarks = ["Fuel for the generator", "Stationery", "Telephone and internet", "Cleaning materials", "Staff transport", "Guest hospitality", "Courier", "Repairs"];
        for (var i = 0; i < 110; i++)
        {
            var date = NotSunday(Day(i));
            var amount = (decimal)rng.Next(500, 25_000);
            var account = expenses[i % expenses.Length];
            var remark = remarks[i % remarks.Length];
            var j = await Submit("Accounting: journals", "/api/accounting/journals", new
            {
                companyId = c.Company, postingDate = D(date), remark,
                lines = new object[]
                {
                    new { accountCode = account, debit = amount, credit = 0m, costCenterId = (Guid?)(i % 2 == 0 ? c.Admin : c.Mill) },
                    new { accountCode = c.Bank, debit = 0m, credit = amount, costCenterId = (Guid?)null },
                },
            });
            if (j is not null)
            {
                bankMoves.Add((date, remark, $"JV {i + 1}", -amount));
            }
        }

        string[] services = ["Security services", "Cleaning services", "Vehicle maintenance", "Consultancy", "Printing", "Internet subscription", "Pest control", "Machine repair"];
        for (var i = 0; i < 105; i++)
        {
            var date = NotSunday(Day(i + 3));
            var bill = await Submit("Accounting: service bills", "/api/accounting/invoices", new
            {
                kind = "Purchase", companyId = c.Company, partyId = Suppliers[(i * 7) % Suppliers.Count], postingDate = D(date), supplierInvoiceNumber = $"SRV-{i + 1:D4}",
                lines = new[] { new { description = services[i % services.Length], quantity = 1m, rate = (decimal)rng.Next(2_000, 60_000), accountCode = "6900", isService = true } },
            });
            if (bill is { } b && i % 3 != 2)
            {
                await PayAsync(c, b, date.AddDays(7), $"SRV pay {i + 1}");
            }
        }

        // Service contracts billed by Ethiopian month (generated when due, like the rent).
        for (var i = 0; i < 105; i++)
        {
            await Try("Accounting: recurring documents", () => api.Post("/api/accounting/recurring", new
            {
                companyId = c.Company, kind = "PurchaseInvoice", name = $"{services[i % services.Length]} contract {i + 1}", calendar = "Ethiopian", frequency = i % 4 == 0 ? "Quarterly" : "Monthly",
                dayOfMonth = 1 + i % 28, startDate = "2026-12-10", endDate = "2027-12-09", partyId = Suppliers[(i * 3) % Suppliers.Count], dueDays = 15,
                invoiceLines = new[] { new { description = $"{services[i % services.Length]} {{month}}", quantity = 1m, rate = (decimal)rng.Next(3_000, 40_000), accountCode = "6900", isService = true, vatApplicable = true } },
            }));
        }

        var localSellers = (await api.Get($"/api/core/parties?companyId={c.Company}")).EnumerateArray().First(p => p.Str("name") == "Local sellers (no TIN)").Id();
        string[] goods = ["Firewood for the boiler, m³", "Sacks of charcoal", "Eggs for the canteen", "Vegetables for the canteen", "Local labour, unloading", "Teff for the canteen, qt"];
        for (var i = 0; i < 105; i++)
        {
            var date = NotSunday(Day(i));
            var voucher = await Submit("Accounting: purchase vouchers", "/api/accounting/invoices", new
            {
                kind = "Purchase", companyId = c.Company, partyId = localSellers, postingDate = D(date),
                seller = new { name = $"{(i % 2 == 0 ? "Ato" : "W/ro")} {(i % 2 == 0 ? MaleNames[i % MaleNames.Length] : FemaleNames[i % FemaleNames.Length])} {FatherNames[i % FatherNames.Length]}",
                    idNumber = $"AD/14/{100_000 + i}", address = $"Adama, kebele {1 + i % 14:D2}", phone = (string?)null },
                lines = new[] { new { description = goods[i % goods.Length], quantity = (decimal)rng.Next(1, 10), rate = (decimal)rng.Next(150, 1_200), accountCode = "6900", isService = false } },
            });
            if (voucher is { } v)
            {
                await PayAsync(c, v, date, $"Cash PV {i + 1}");
            }
        }
    }

    private async Task CashAsync(DemoContext c)
    {
        log.WriteLine("• Volume: cash transactions and petty cash requests");
        string[] payments = ["Tea and coffee", "Taxi fare", "Photocopies", "Water delivery", "Small repairs", "Postage", "Bread for the canteen", "Market supplies"];

        // Approves what is waiting (petty cash tops itself up below its minimum), rejecting one in eight.
        var decided = 0;
        async Task DecideAsync()
        {
            foreach (var r in (await api.Get($"/api/cash/petty-cash-requests?companyId={c.Company}")).EnumerateArray().Where(r => r.Str("status") == "Pending"))
            {
                if (++decided % 8 == 0)
                {
                    await Try("Cash: petty cash rejected", () => api.Post($"/api/cash/petty-cash-requests/{r.Id()}/reject", new { reason = "Use what is in the box first" }));
                }
                else
                {
                    await Try("Cash: petty cash approved", () => api.Post($"/api/cash/petty-cash-requests/{r.Id()}/approve", new { fundingFrom = "SourceAccount" }));
                }
            }
        }

        for (var i = 0; i < 130; i++)
        {
            var date = NotSunday(Day(i));
            await DecideAsync();
            await Try("Cash: petty cash requests", () => api.Post("/api/cash/petty-cash-requests",
                new { cashierId = c.Counter, amount = (decimal)rng.Next(2_000, 9_000), remarks = $"Change float, day {i + 1}" }));
            if (i % 2 == 0)
            {
                await Try("Cash: transactions", () => api.Post("/api/cash/transactions", new
                {
                    cashierId = c.Counter, kind = "Receipt", amount = (decimal)rng.Next(1_000, 12_000), counterAccountCode = "4100", description = "Bran sold at the gate", date = D(date),
                }));
            }
            else
            {
                await Try("Cash: transactions", () => api.Post("/api/cash/transactions", new
                {
                    cashierId = c.Petty, kind = "Payment", amount = (decimal)rng.Next(80, 900), counterAccountCode = "6900", description = payments[i % payments.Length], date = D(date),
                }));
            }
        }
    }

    private async Task AssetsAsync(DemoContext c)
    {
        log.WriteLine("• Volume: assets with moves and loans");
        (Guid Category, string Name, decimal Cost)[] kinds =
        [
            (c.Computers, "Desktop computer", 45_000m), (c.Computers, "Laptop", 65_000m), (c.Computers, "Printer", 28_000m), (c.Plant, "Weighing scale", 38_000m),
            (c.Plant, "Hand pallet truck", 32_000m), (c.Plant, "Welding machine", 54_000m), (c.Plant, "Air compressor", 120_000m), (c.Vehicles, "Motorcycle", 160_000m),
            (c.Plant, "Office furniture set", 40_000m), (c.Plant, "Water pump", 75_000m),
        ];
        string[] locations = ["Head office", "Flour mill", "Pasta plant", "Main depot", "Addis depot", "Laboratory", "Workshop"];
        string[] custodians = ["Store keeper", "Mill supervisor", "Pasta supervisor", "IT officer", "Transport section", "Quality officer", "Workshop foreman"];
        var assets = new List<Guid>();
        for (var i = 0; i < 110; i++)
        {
            var kind = kinds[i % kinds.Length];
            var asset = await Submit("Assets: register", "/api/assets/assets", new
            {
                companyId = c.Company, description = $"{kind.Name} #{i + 1}", categoryId = kind.Category, availableForUse = D(NotSunday(new DateOnly(2026, 11, 10).AddDays(i % 10))),
                cost = kind.Cost + rng.Next(0, 20) * 1_000m, residualValue = 0m, openingAccumulatedDepreciation = 0m, tagNumber = $"AFC-V-{i + 1:D3}",
                location = locations[i % locations.Length], custodian = custodians[i % custodians.Length], purchaseReference = $"GRN-{i + 1:D4}",
            }, "/api/assets/assets");
            if (asset is { } a)
            {
                assets.Add(a.Id());
            }
        }

        for (var i = 0; i < assets.Count; i++)
        {
            await Try("Assets: moves", () => api.Post($"/api/assets/assets/{assets[i]}/transfer", new
            {
                date = D(new DateOnly(2026, 11, 21)), location = locations[(i + 3) % locations.Length], custodian = custodians[(i + 2) % custodians.Length], reason = "Reallocated",
            }));
        }

        string[] borrowers = ["Abay Agro Processing PLC", "Adama Bakers' Association", "Adama Science and Technology University", "Oromia Flour Millers' Association", "Nazret Hotel"];
        for (var i = 0; i < Math.Min(105, assets.Count); i++)
        {
            var loan = await Try("Assets: loans", () => api.Post("/api/assets/loans", new
            {
                assetId = assets[i], borrowerName = borrowers[i % borrowers.Length], startDate = D(new DateOnly(2026, 11, 22)), expectedReturnDate = D(new DateOnly(2026, 12, 22)),
                remark = "Lent for their event",
            }));
            if (loan is { } l && i % 3 == 0)
            {
                await Try("Assets: loans returned", () => api.Post($"/api/assets/loans/{l.Id()}/return", new { date = D(new DateOnly(2026, 11, 26)), condition = "Good" }));
            }
        }
    }

    private async Task MaintenanceAsync(DemoContext c)
    {
        log.WriteLine("• Volume: maintenance requests and plans");
        Guid[] stations = [c.MillLine, c.Press, c.Pack];
        Guid[] departments = [c.Mechanical, c.Electrical];
        string[] problems = ["Unusual noise from the gearbox", "Belt slipping", "Motor overheating", "Sensor not reading", "Oil leak", "Vibration above normal", "Seal worn", "Fuse blowing"];
        string[] priorities = ["Low", "Normal", "High", "Urgent"];
        string[] mtypes = ["Breakdown", "Preventive", "Improvement"];
        var technicians = Employees.Skip(80).Take(30).ToList();
        for (var i = 0; i < 110; i++)
        {
            var date = NotSunday(Day(i));
            var request = await Try("Manufacturing: maintenance requests", () => api.Post("/api/manufacturing/maintenance", new
            {
                companyId = c.Company, requestDate = D(date), type = mtypes[i % mtypes.Length], priority = priorities[i % priorities.Length], workstationId = stations[i % 3],
                departmentId = departments[i % 2], description = problems[i % problems.Length], downFrom = (DateTimeOffset?)null,
            }));
            if (request is not { } r || i % 6 == 5)
            {
                continue; // still open
            }

            await Try("Manufacturing: maintenance labour", () => api.Post($"/api/manufacturing/maintenance/{r.Id()}/labour",
                new { employeeId = technicians[i % technicians.Count], date = D(date), hours = (decimal)rng.Next(1, 6), note = "Checked and fixed" }));
            await Try("Manufacturing: maintenance completed", () => api.Post($"/api/manufacturing/maintenance/{r.Id()}/complete", new { downTo = (DateTimeOffset?)null, note = "Done" }));
        }

        string[] works = ["Lubricate bearings", "Check belts and alignment", "Clean sieves", "Inspect electrical panel", "Calibrate scales", "Change gearbox oil", "Clean dryer fans"];
        for (var i = 0; i < 105; i++)
        {
            await Try("Manufacturing: maintenance plans", () => api.Post("/api/manufacturing/maintenance-plans", new
            {
                companyId = c.Company, name = $"{works[i % works.Length]} ({i + 1})", workstationId = stations[i % 3], departmentId = departments[i % 2], type = "Preventive", priority = "Normal",
                work = works[i % works.Length], everyDays = 30 + 15 * (i % 12), startDate = "2026-07-08",
            }));
        }
    }

    private async Task HrAsync(DemoContext c)
    {
        log.WriteLine("• Volume: leave, attendance, claims, advances, discipline, guarantees, appraisals, separations");
        var staff = Employees;

        for (var i = 0; i < 120; i++)
        {
            var from = NotSunday(new DateOnly(2026, 11, 23).AddDays(i % 30));
            var leave = await Try("HR: leave applications", () => api.Post("/api/hr/leave-applications", new
            {
                employeeId = staff[i], type = i % 7 == 0 ? "Sick" : "Annual", fromDate = D(from), toDate = D(from.AddDays(i % 3)),
            }));
            if (leave is { } l && i % 4 != 3)
            {
                await Try("HR: leave approved", () => api.Post($"/api/hr/leave-applications/{l.Id()}/approve"));
            }
        }

        // A fingerprint device log for Hidar so far: about 160 employees, mostly on time, some late, a few absences and forgotten outs, some Saturday and Sunday work.
        var numbers = (await api.Get($"/api/core/employees?companyId={c.Company}")).EnumerateArray().ToDictionary(e => e.Id(), e => e.Str("number"));
        var deviceLog = new System.Text.StringBuilder();
        foreach (var employee in staff.Skip(40).Take(160))
        {
            var badge = int.Parse(new string(numbers[employee].Where(char.IsAsciiDigit).ToArray()), CultureInfo.InvariantCulture);
            for (var day = new DateOnly(2026, 11, 10); day <= new DateOnly(2026, 11, 27); day = day.AddDays(1))
            {
                var roll = rng.Next(100);
                if ((day.DayOfWeek == DayOfWeek.Sunday && roll > 8) || (day.DayOfWeek != DayOfWeek.Sunday && roll < 4))
                {
                    continue; // rest day, or absent
                }

                var inAt = day.ToDateTime(new TimeOnly(7, 40)).AddMinutes(roll < 15 ? rng.Next(30, 75) : rng.Next(0, 30));
                var outAt = day.ToDateTime(day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? new TimeOnly(12, 0) : new TimeOnly(17, 0)).AddMinutes(rng.Next(-5, roll > 90 ? 150 : 25));
                deviceLog.Append(CultureInfo.InvariantCulture, $"{badge}\t{inAt:yyyy-MM-dd HH:mm:ss}\t1\t0\t1\t0\n");
                if (roll is not (>= 4 and < 6))
                {
                    deviceLog.Append(CultureInfo.InvariantCulture, $"{badge}\t{outAt:yyyy-MM-dd HH:mm:ss}\t1\t1\t1\t0\n"); // otherwise the out was forgotten
                }
            }
        }

        await Try("HR: device punches", () => api.Post("/api/hr/checkins/import", new { companyId = c.Company, text = deviceLog.ToString(), device = "Main gate" }));

        // Training: the year's plan, trainings held against it (most completed with results, ratings and impact), and education commitments.
        string[] subjects = ["Food safety (HACCP)", "Fire safety and first aid", "Forklift operation", "Preventive maintenance", "Excel for accountants", "IFRS for SMEs",
            "Customer service", "Leadership for supervisors", "Quality control sampling", "Warehouse management", "Occupational safety", "Boiler operation"];
        string[] providers = ["Ethiopian Conformity Assessment Enterprise", "In-house", "Ethiopian Management Institute", "Federal TVET Institute", "Accounting and Auditing Board"];
        var fy = EthiopianFiscalYear.Containing(DateOnly.FromDateTime(DateTime.Today)).Year;
        var lines = new List<Guid>();
        for (var i = 0; i < 100; i++)
        {
            var line = await Try("HR: training plan", () => api.Post("/api/hr/training-plans", new
            {
                companyId = c.Company, fiscalYear = fy, plan = new
                {
                    subject = $"{subjects[i % subjects.Length]}{(i >= subjects.Length ? $" (group {(i / subjects.Length) + 1})" : string.Empty)}", kind = i % 3 == 0 ? "External" : "Internal",
                    provider = providers[i % providers.Length], location = i % 4 == 0 ? "Addis Ababa" : "Adama", priority = new[] { "High", "Medium", "Low" }[i % 3],
                    skillGap = "Supervisors report the skill is missing in the department", expectedOutcome = "Fewer errors and stoppages; work done to the standard",
                    plannedCost = 15_000m + (i % 9 * 5_000m), femaleTrainees = 2 + (i % 5), maleTrainees = 3 + (i % 4), months = new[] { 1 + (i % 10), 1 + ((i + 3) % 10) },
                    departments = new[] { Departments[i % Departments.Length] },
                },
            }));
            if (line is { } l && i % 5 != 4)
            {
                await Try("HR: training plan approved", () => api.Post($"/api/hr/training-plans/{l.Id()}/approve"));
                lines.Add(l.Id());
            }
        }

        for (var i = 0; i < 100 && lines.Count > 0; i++)
        {
            var start = NotSunday(new DateOnly(2026, 7, 13).AddDays(i * 2));
            var end = start.AddDays(1 + (i % 4));
            var people = Enumerable.Range(0, 3 + (i % 6)).Select(k => staff[(i * 5 + k * 11) % Math.Min(staff.Count, 230)]).Distinct().ToArray();
            var ev = await Try("HR: trainings", () => api.Post("/api/hr/trainings", new
            {
                companyId = c.Company, title = subjects[i % subjects.Length], kind = i % 3 == 0 ? "External" : "Internal", planId = i % 7 == 6 ? (Guid?)null : lines[i % lines.Count],
                provider = providers[i % providers.Length], location = i % 4 == 0 ? "Addis Ababa" : "Adama", startDate = D(start), endDate = D(end), cost = 8_000m + (i % 7 * 3_000m),
                employeeIds = people,
            }));
            if (ev is not { } e || end >= DateOnly.FromDateTime(DateTime.Today))
            {
                continue; // still to come
            }

            var id = e.Id();
            var days = e.GetProperty("days").GetInt32();
            foreach (var (person, k) in people.Select((p, k) => (p, k)))
            {
                var absent = k == 4;
                var passed = !absent && rng.Next(10) > 1;
                await Try("HR: training results", () => api.Put($"/api/hr/trainings/{id}/trainees/{person}/result", new
                {
                    daysPresent = absent ? 0 : days - (rng.Next(6) == 0 ? 1 : 0), result = absent ? "Absent" : passed ? "Passed" : "Failed",
                    score = absent ? (decimal?)null : passed ? rng.Next(60, 98) : rng.Next(30, 59), certificate = passed ? $"TRN-{i + 1:000}-{k + 1:00}" : null,
                }));
            }

            if (i % 9 == 8)
            {
                continue; // results in, not completed yet
            }

            await Try("HR: trainings completed", () => api.Post($"/api/hr/trainings/{id}/complete"));
            foreach (var (person, k) in people.Select((p, k) => (p, k)).Where(x => x.k != 4))
            {
                await Try("HR: training ratings", () => api.Put($"/api/hr/trainings/{id}/trainees/{person}/evaluation", new { rating = 3 + rng.Next(3), note = k == 0 ? "Practical and well organised" : null }));
                if (i < 50)
                {
                    await Try("HR: training impact", () => api.Put($"/api/hr/trainings/{id}/trainees/{person}/impact", new { rating = 2 + rng.Next(4), note = k == 0 ? "Applies it on the line" : null }));
                }
            }
        }

        string[] programs = ["BSc in Food Engineering", "BA in Accounting and Finance", "Diploma in Electrical Installation", "MBA", "BSc in Mechanical Engineering", "MSc in Food Science",
            "Diploma in Laboratory Technology", "BA in Management"];
        string[] schools = ["Addis Ababa University", "Adama Science and Technology University", "Haramaya University", "Bahir Dar University", "Ethiopian Civil Service University", "Hawassa University"];
        string[] levels = ["Degree", "Degree", "Diploma", "Masters", "Degree", "Masters", "Diploma", "Degree"];
        string[] names = ["Tesfaye Bekele", "Almaz Girma", "Mulugeta Haile", "Selam Tadesse", "Getachew Alemu", "Meron Wolde", "Kebede Ayana", "Hiwot Desta"];
        for (var i = 0; i < 100; i++)
        {
            var begin = new DateOnly(2019 + (i % 6), 9, 11);
            var finish = begin.AddMonths(i % 8 is 2 or 6 ? 24 : i % 8 is 3 or 5 ? 18 : 48).AddDays(-60);
            var commitment = await Try("HR: training commitments", () => api.Post("/api/hr/training-commitments", new
            {
                employeeId = staff[(i * 3) % Math.Min(staff.Count, 230)], program = programs[i % programs.Length], institution = schools[i % schools.Length], level = levels[i % levels.Length],
                startDate = D(begin), endDate = D(finish), cost = 40_000m + (i % 10 * 15_000m), serviceMonths = 12 * (1 + (i % 4)),
                guarantor = new { fullName = names[i % names.Length], phone = $"09{11_000_000 + (i * 7_919):00000000}", subCity = "Adama", woreda = $"{1 + (i % 14):00}", kebele = $"{1 + (i % 20):00}",
                    houseNumber = $"{100 + i}", workplace = i % 2 == 0 ? "Ethio Telecom" : "Commercial Bank of Ethiopia", monthlySalary = 12_000m + (i % 6 * 3_000m) },
                witnesses = new[] { names[(i + 3) % names.Length], names[(i + 5) % names.Length] },
                employeeObligation = "Complete the study and serve the company for the months agreed after graduating",
                companyObligation = "Pay the tuition and keep paying the salary during the study",
            }));
            if (commitment is { } cm && i % 10 != 9)
            {
                await Try(i % 10 == 8 ? "HR: training commitments rejected" : "HR: training commitments approved", () => i % 10 == 8
                    ? api.Post($"/api/hr/training-commitments/{cm.Id()}/reject", new { reason = "The program is not related to the employee's work" })
                    : api.Post($"/api/hr/training-commitments/{cm.Id()}/approve", new { }));
            }
        }

        // Personal records for every active employee: birth and identity, contacts, children, education (most authenticated), earlier work; a few left incomplete.
        string[] regions = ["Oromia", "Amhara", "Addis Ababa", "Sidama", "South Ethiopia", "Tigray", "Harari"];
        string[] towns = ["Adama", "Bishoftu", "Debre Birhan", "Addis Ababa", "Hawassa", "Mojo", "Asella"];
        string[] fields = ["Accounting", "Mechanical Engineering", "Food Technology", "Electrical Installation", "Management", "Chemistry", "Economics", "Computer Science"];
        string[] kidNames = ["Abel", "Liya", "Nahom", "Ruth", "Yonas", "Betty", "Kidus", "Mahlet"];
        foreach (var (person, i) in (await api.Get($"/api/core/employees?companyId={c.Company}")).EnumerateArray().Where(e => e.Str("status") == "Active").Select((e, i) => (e, i)))
        {
            var id = person.Id();
            var joined = DateOnly.Parse(person.Str("dateOfJoining"), CultureInfo.InvariantCulture);
            var born = joined.AddYears(-(19 + (i % 30))).AddDays(-(i * 37 % 365));
            var path = $"/api/hr/employees/{id}/record";
            var incomplete = i % 7 == 3;
            var married = i % 3 != 0;
            await Try("HR: personal records", () => api.Put($"{path}/personal", new
            {
                dateOfBirth = D(born), birthPlace = new { region = regions[i % regions.Length], town = towns[i % towns.Length], woreda = $"{1 + (i % 12):00}", kebele = $"{1 + (i % 18):00}" },
                maritalStatus = married ? "Married" : "NeverMarried", motherName = $"{kidNames[(i + 3) % kidNames.Length]}a {names[i % names.Length].Split(' ')[1]}",
                spouseName = married ? names[(i + 1) % names.Length] : null, faydaNumber = incomplete ? null : $"{(4_000_000_000_000L + (i * 7_919_123L)) % 1_000_000_000_000L:000000000000}",
                pensionNumber = incomplete && i % 2 == 0 ? null : $"POESSA-{100_000 + i}",
            }));
            await Try("HR: personal records", () => api.Put($"{path}/contact", new
            {
                phone = $"09{11_000_000 + (i * 1_313) % 88_000_000:00000000}", personalEmail = i % 4 == 0 ? $"staff{i}@example.com" : null,
                address = new { region = "Oromia", subCity = "Adama", woreda = $"{1 + (i % 14):00}", kebele = $"{1 + (i % 20):00}", houseNumber = $"{200 + i}" },
                emergency = incomplete ? null : new { name = married ? names[(i + 1) % names.Length] : names[(i + 2) % names.Length], relationship = married ? "Spouse" : "Brother", phone = $"07{22_000_000 + i * 977:00000000}" },
            }));
            if (married && i % 4 != 0)
            {
                var kids = Enumerable.Range(0, 1 + (i % 3)).Select(k => new { name = kidNames[(i + k) % kidNames.Length], sex = (i + k) % 2 == 0 ? "Male" : "Female",
                    dateOfBirth = D(DateOnly.FromDateTime(DateTime.Today).AddYears(-(1 + k * 3 + (i % 5)))) }).ToArray();
                await Try("HR: children", () => api.Put($"{path}/children", kids));
            }

            if (!incomplete)
            {
                var level = new[] { "Grade 12", "TVET Level III", "TVET Level IV", "Diploma", "Degree", "Degree", "Masters" }[i % 7];
                var finished = Math.Min(born.Year + 18 + (i % 6), joined.Year);
                var schooling = level == "Masters"
                    ? new object[] { new { level = "Degree", field = fields[i % fields.Length], institution = schools[i % schools.Length], yearCompleted = finished - 2, cgpa = 2.8m + (i % 10) / 10m },
                                     new { level, field = fields[(i + 1) % fields.Length], institution = schools[(i + 1) % schools.Length], yearCompleted = finished, cgpa = 3.2m } }
                    : new object[] { new { level, field = level == "Grade 12" ? string.Empty : fields[i % fields.Length], institution = level == "Grade 12" ? "Adama Preparatory School" : schools[i % schools.Length],
                        yearCompleted = finished, cgpa = level is "Degree" or "Diploma" ? 2.5m + (i % 14) / 10m : (decimal?)null } };
                await Try("HR: education", () => api.Put($"{path}/education", schooling));
                if (i % 5 != 0)
                {
                    await Try("HR: education authenticated", () => api.Post($"{path}/education/0/verify"));
                }
            }

            var gap = 1 + (i % 6);
            if (i % 3 != 2 && joined.Year - gap > born.Year + 20)
            {
                await Try("HR: earlier work", () => api.Put($"{path}/experience", new[]
                {
                    new { employer = new[] { "Awash Bank", "Ethio Telecom", "Moha Soft Drinks", "Kality Foods", "Ethiopian Airlines" }[i % 5], position = "Officer",
                          from = D(joined.AddYears(-gap)), to = D(joined.AddDays(-15)) },
                }));
            }
        }

        // Earlier years' annual leave (the base script gives 2019's), so balances carry days from 2016 on and the oldest can be lapsed under Leave plans.
        foreach (var year in new[] { 2016, 2017, 2018 })
        {
            await Try("HR: earlier leave allocations", () => api.Post("/api/hr/leave-allocations", new { companyId = c.Company, fiscalYear = year }));
        }

        // Annual leave plans for the year: one or two parts between Tahsas and Sene; most approved, some rejected, the first part applied for on a few.
        var planYear = EthiopianFiscalYear.Containing(DateOnly.FromDateTime(DateTime.Today)).Year;
        var planStart = new DateOnly(2026, 12, 14);
        for (var i = 0; i < 150; i++)
        {
            var first = NotSunday(planStart.AddDays(i % 150));
            var second = NotSunday(first.AddDays(70 + i % 40));
            var parts = i % 3 == 0
                ? new[] { new { from = D(first), to = D(first.AddDays(6 + i % 5)) } }
                : new[] { new { from = D(first), to = D(first.AddDays(3 + i % 3)) }, new { from = D(second), to = D(second.AddDays(2 + i % 4)) } };
            var plan = await Try("HR: leave plans", () => api.Post("/api/hr/leave-plans", new { employeeId = staff[150 + i], fiscalYear = planYear, parts }));
            if (plan is not { } p || i % 6 == 5)
            {
                continue; // still proposed
            }

            if (i % 10 == 4)
            {
                await Try("HR: leave plans rejected", () => api.Post($"/api/hr/leave-plans/{p.Id()}/reject", new { reason = "The department is short of staff then; please choose other dates" }));
                continue;
            }

            await Try("HR: leave plans approved", () => api.Post($"/api/hr/leave-plans/{p.Id()}/approve", new { }));
            if (i % 4 == 0)
            {
                await Try("HR: leave applied from plans", () => api.Post($"/api/hr/leave-plans/{p.Id()}/parts/0/apply"));
            }
        }

        for (var i = 0; i < 150; i++)
        {
            await Try("HR: attendance", () => api.Put("/api/hr/attendance",
                new { employeeId = staff[i], date = D(NotSunday(new DateOnly(2026, 11, 10).AddDays(i % 12))), status = i % 3 == 0 ? "HalfDay" : "Absent" }));
        }

        // Per diem grades and claims.
        var perDiem = new List<Guid>();
        foreach (var (code, name, rate) in new[] { ("PD-1", "Workers", 350m), ("PD-2", "Officers", 500m), ("PD-3", "Senior officers", 700m), ("PD-4", "Managers", 950m) })
        {
            if (await Try("HR: per diem grades", () => api.Post("/api/hr/per-diem-grades",
                    new { companyId = c.Company, grade = new { code, name, dailyRate = rate, bedLimitPerNight = rate * 1.5m, monthlyExpenseLimit = rate * 10m } })) is { } g)
            {
                perDiem.Add(g.Id());
            }
        }

        for (var i = 0; i < 120 && perDiem.Count > 0; i++)
        {
            await Try("HR: per diem grade of employee", () => api.Put($"/api/hr/employees/{staff[i]}/per-diem-grade", new { gradeId = perDiem[i % perDiem.Count] }));
        }

        for (var i = 0; i < 110; i++)
        {
            var from = NotSunday(Day(30 + i));
            var trip = i % 3 != 2;
            var draft = await Try("HR: claims", () => api.Post("/api/hr/claims", trip
                ? new { employeeId = staff[i], kind = "PerDiem", date = D(from.AddDays(4)), purpose = "Field work", destination = Towns[i % Towns.Length], fromDate = D(from), toDate = D(from.AddDays(2)),
                    hotelReceipts = 0m, amount = 0m }
                : (object)new { employeeId = staff[i], kind = "Expense", date = D(from), purpose = "Taxi and copies", amount = (decimal)rng.Next(100, 900) }), count: false);
            if (draft is not { } d)
            {
                continue;
            }

            await Try("HR: claims", () => api.Post($"/api/hr/claims/{d.Id()}/submit"));
            if (i % 5 == 4)
            {
                await Try("HR: claims rejected", () => api.Post($"/api/hr/claims/{d.Id()}/reject", new { reason = "No receipts" }));
                continue;
            }

            if (await Try("HR: claims approved", () => api.Post($"/api/hr/claims/{d.Id()}/approve")) is not null && i % 5 != 3)
            {
                await Try("HR: claims paid", () => api.Post($"/api/hr/claims/{d.Id()}/pay", new { date = D(from.AddDays(6)), fromAccountCode = "1110", reference = $"PCV {i + 1}" }));
            }
        }

        for (var i = 0; i < 105; i++)
        {
            var date = NotSunday(new DateOnly(2026, 11, 10).AddDays(i % 15));
            var draft = await Try("HR: employee advances", () => api.Post("/api/hr/advances", new
            {
                employeeId = staff[120 + i], date = D(date), purpose = $"Trip to {Towns[i % Towns.Length]}", amount = (decimal)rng.Next(1_000, 6_000), settleBy = D(date.AddDays(30)),
            }), count: false);
            if (draft is not { } d)
            {
                continue;
            }

            await Try("HR: employee advances", () => api.Post($"/api/hr/advances/{d.Id()}/submit"));
            if (i % 6 != 5 && await Try("HR: advances approved", () => api.Post($"/api/hr/advances/{d.Id()}/approve")) is not null && i % 6 != 4)
            {
                await Try("HR: advances paid", () => api.Post($"/api/hr/advances/{d.Id()}/pay", new { date = D(date), fromAccountCode = "1110" }));
            }
        }

        // Discipline.
        var measures = new List<(Guid Id, string Kind)>();
        foreach (var (name, kind, months) in new[] { ("Oral warning", "OralWarning", (int?)6), ("Written warning", "WrittenWarning", 12), ("Final warning", "FinalWarning", 12), ("Suspension without pay", "SuspensionWithoutPay", 12) })
        {
            if (await Try("HR: disciplinary measures", () => api.Post("/api/hr/disciplinary-types", new { companyId = c.Company, type = new { name, kind, validityMonths = months } })) is { } t)
            {
                measures.Add((t.Id(), kind));
            }
        }

        string[] faults = ["Late for work five times", "Absent without permission", "Left the machine running unattended", "Did not wear protective equipment", "Insulted a colleague"];
        for (var i = 0; i < 105 && measures.Count > 0; i++)
        {
            var (typeId, kind) = measures[i % measures.Count];
            var date = NotSunday(Day(20 + i));
            var suspension = kind == "SuspensionWithoutPay";
            await Submit("HR: disciplinary actions", "/api/hr/disciplinary-actions", new
            {
                employeeId = staff[i], typeId, date = D(date), incidentDate = D(date.AddDays(-2)), knownOn = D(date.AddDays(-1)), description = faults[i % faults.Length],
                suspensionFrom = suspension ? D(date.AddDays(1)) : null, suspensionTo = suspension ? D(date.AddDays(3)) : null,
            });
        }

        // Guarantees: guarantors for staff handling cash or goods; guarantees staff give for others.
        string[] collaterals = ["Salary of the guarantor", "Bank deposit", "Share certificate"];
        var collateralIds = new List<Guid> { c.Deed };
        foreach (var name in collaterals)
        {
            if (await Try("HR: collateral types", () => api.Post("/api/hr/collateral-types", new { companyId = c.Company, type = new { name } })) is { } t)
            {
                collateralIds.Add(t.Id());
            }
        }

        for (var i = 0; i < 60; i++)
        {
            var employee = staff[i];
            await Submit("HR: guarantees", "/api/hr/guarantees", new
            {
                employeeId = employee, kind = "OfEmployee", date = "2026-08-15",
                guarantor = new
                {
                    fullName = $"{Pick(MaleNames)} {Pick(FatherNames)} {Pick(FatherNames)}", dateOfBirth = D(new DateOnly(1960, 1, 1).AddDays(rng.Next(0, 12_000))),
                    subCity = Pick(Towns), woreda = $"{rng.Next(1, 15):D2}", houseNumber = $"{rng.Next(100, 9_999)}", phone = $"09{rng.Next(10_000_000, 99_999_999)}",
                    placeOfWork = Pick(["Ethio Telecom", "Commercial Bank of Ethiopia", "Adama city administration", "Ethiopian Airlines", "Own business"]), monthlyIncome = (decimal)rng.Next(8_000, 40_000),
                },
                collateralTypeId = i % 2 == 0 ? collateralIds[i % collateralIds.Count] : (Guid?)null, collateralValue = i % 2 == 0 ? (decimal?)rng.Next(200_000, 3_000_000) : null,
                collateralDescription = i % 2 == 0 ? "Document held by HR" : null,
                witnesses = new[] { new { employeeId = staff[(i + 100) % staff.Count] }, new { employeeId = staff[(i + 101) % staff.Count] } },
            }, "/api/hr/guarantees");
        }

        for (var i = 0; i < 50; i++)
        {
            await Submit("HR: guarantees", "/api/hr/guarantees", new
            {
                employeeId = staff[60 + i], kind = "ForOthers", date = D(NotSunday(Day(30 + i))), beneficiary = Pick(["Commercial Bank of Ethiopia", "Awash Bank", "Oromia Credit and Saving", "Dashen Bank"]),
                guaranteedPerson = $"{Pick(MaleNames)} {Pick(FatherNames)}", amount = (decimal)rng.Next(30_000, 300_000), remark = "Salary guarantee for a loan",
            }, "/api/hr/guarantees");
        }

        // Appraisals for the first half of FY 2019.
        var template = await Try("HR: appraisal templates", () => api.Post("/api/hr/appraisal-templates", new
        {
            companyId = c.Company, template = new
            {
                name = "Production staff",
                criteria = new[] { new { name = "Quality of work", weight = 40m }, new { name = "Output", weight = 30m }, new { name = "Attendance", weight = 20m }, new { name = "Safety", weight = 10m } },
            },
        }));
        foreach (var area in new[] { "Machine handling", "Computer skills", "Team work", "Safety awareness" })
        {
            await Try("HR: improvement areas", () => api.Post("/api/hr/improvement-areas", new { companyId = c.Company, name = area }));
        }

        if (template is { } tpl)
        {
            decimal[] weights = [40m, 30m, 20m, 10m];
            string[] criteria = ["Quality of work", "Output", "Attendance", "Safety"];
            Dictionary<string, decimal> Scores() => criteria.Select((name, k) => (name, score: decimal.Round(weights[k] * (decimal)(0.5 + rng.NextDouble() * 0.5), 0)))
                .ToDictionary(x => x.name, x => x.score);
            for (var i = 0; i < 120; i++)
            {
                var appraisal = await Try("HR: appraisals", () => api.Post("/api/hr/appraisals",
                    new { employeeId = staff[i], templateId = tpl.Id(), periodFrom = "2026-07-08", periodTo = "2027-01-07" }));
                if (appraisal is not { } a || i % 5 == 4)
                {
                    continue;
                }

                await Try("HR: self assessments", () => api.Put($"/api/hr/appraisals/{a.Id()}/self", new { scores = Scores(), reflection = "Met most of my targets" }));
                if (i % 5 < 3)
                {
                    await Try("HR: appraisals reviewed", () => api.Post($"/api/hr/appraisals/{a.Id()}/review",
                        new { scores = Scores(), improvementAreas = new[] { Pick(["Machine handling", "Computer skills", "Team work", "Safety awareness"]) }, comment = "Reviewed with the supervisor" }));
                }
            }
        }

        // Promotions (onto a higher grade, pay never lower) and transfers between departments and to the Addis depot.
        var scale = (await api.Get($"/api/payroll/salary-grades?companyId={c.Company}")).EnumerateArray().OrderBy(g => g.GetProperty("rank").GetInt32()).ToList();
        var placements = (await api.Get($"/api/payroll/salary-grades/placements?companyId={c.Company}&asOf=2026-11-15")).EnumerateArray()
            .ToDictionary(p => p.G("employeeId"), p => p.Str("gradeCode"));
        var promoted = 0;
        foreach (var employee in staff.Skip(20).Where(e => placements.ContainsKey(e)).Take(140))
        {
            if (promoted >= 60)
            {
                break;
            }

            var at = scale.FindIndex(g => g.Str("code") == placements[employee]);
            if (at < 0 || at + 1 >= scale.Count)
            {
                continue;
            }

            var next = scale[at + 1];
            var change = await Try("HR: promotions", () => api.Post("/api/hr/job-changes", new
            {
                companyId = c.Company, kind = "Promotion", effectiveDate = D(NotSunday(new DateOnly(2026, 11, 16).AddDays(promoted % 12))),
                reason = "Internal vacancy filled after competition", employeeIds = new[] { employee }, toDesignation = next.Str("name"), toGradeId = next.Id(),
            }), count: false);
            if (change is { } ch && await Try("HR: promotions", () => api.Post($"/api/hr/job-changes/{ch.Id()}/approve")) is not null)
            {
                promoted++;
            }
        }

        string[] newDepartments = ["Warehouse Addis", "Sales", "Quality control", "Packing", "Stores"];
        var centres = new[] { c.Sales, c.Admin, c.Mill, c.Pasta };
        var movers = staff.Skip(20).Take(120).ToList(); // still employed (separations are further down the list), each moved once
        var taken = 0;
        for (var i = 0; i < 50 && taken < movers.Count; i++)
        {
            var group = movers.Skip(taken).Take(1 + i % 2).Where(e => jobOf.TryGetValue(e, out var j) && j.Department != newDepartments[i % newDepartments.Length]).ToArray();
            taken += 1 + i % 2;
            if (group.Length == 0)
            {
                continue;
            }

            var change = await Try("HR: transfers", () => api.Post("/api/hr/job-changes", new
            {
                companyId = c.Company, kind = "Transfer", effectiveDate = D(NotSunday(new DateOnly(2026, 10, 11).AddDays(i % 30))), reason = i % 2 == 0 ? "Depot staffing" : "Reorganisation",
                employeeIds = group, toDepartment = newDepartments[i % newDepartments.Length], toLocation = i % 3 == 0 ? "Addis Ababa depot" : null,
                costCenterId = i % 4 == 0 ? centres[i % centres.Length] : (Guid?)null,
            }), count: false);
            if (change is { } ch && i % 10 != 9)
            {
                await Try("HR: transfers", () => api.Post($"/api/hr/job-changes/{ch.Id()}/approve"));
            }
        }

        // Internal vacancies: drafts, open ones taking applications, competitions being scored, and awarded ones with the winners' promotion prepared.
        string[] posts = ["Store supervisor", "Shift supervisor", "Quality officer", "Senior accountant", "Maintenance foreman", "Sales supervisor", "HR officer", "Purchasing officer"];
        var high = scale.Count > 0 ? scale.Skip(Math.Max(0, scale.Count - 3)).ToList() : [];
        var lowStaff = staff.Take(140).Where(e => placements.TryGetValue(e, out var g) && scale.FindIndex(x => x.Str("code") == g) < scale.Count - 3).ToList();
        for (var i = 0; i < 100 && high.Count > 0 && lowStaff.Count > 3; i++)
        {
            var grade = high[i % high.Count];
            // Applications are only taken until the closing date (checked against today), so the vacancies are dated around the day of the load.
            var announced = NotSunday(DateOnly.FromDateTime(DateTime.Today).AddDays(-(i % 10)));
            var vacancy = await Try("HR: internal vacancies", () => api.Post("/api/hr/vacancies", new
            {
                companyId = c.Company, date = D(announced), designation = posts[i % posts.Length], department = Departments[i % Departments.Length], location = "Adama",
                gradeId = grade.Id(), positions = 1 + i % 2, closingDate = D(announced.AddDays(21)), passMark = 60m,
                requirements = "Relevant diploma or degree and at least three years of experience in the company",
                criteria = new[] { new { name = "Written test", weight = 40m }, new { name = "Interview", weight = 30m }, new { name = "Experience", weight = 15m }, new { name = "Last appraisal", weight = 15m } },
            }));
            if (vacancy is not { } vac || i % 5 == 0)
            {
                continue; // a draft
            }

            var id = vac.Id();
            await Try("HR: vacancies opened", () => api.Post($"/api/hr/vacancies/{id}/open"));
            var applicants = Enumerable.Range(0, 2 + i % 3).Select(k => lowStaff[(i * 7 + k * 13) % lowStaff.Count]).Distinct().ToList();
            foreach (var employee in applicants)
            {
                await Try("HR: vacancy applicants", () => api.Post($"/api/hr/vacancies/{id}/applicants", new { employeeId = employee }));
            }

            if (i % 5 == 1)
            {
                continue; // still open
            }

            await Try("HR: vacancies closed", () => api.Post($"/api/hr/vacancies/{id}/close"));
            foreach (var employee in applicants)
            {
                await Try("HR: vacancy scores", () => api.Put($"/api/hr/vacancies/{id}/applicants/{employee}/scores", new
                {
                    scores = new Dictionary<string, decimal> { ["Written test"] = rng.Next(18, 40), ["Interview"] = rng.Next(12, 30), ["Experience"] = rng.Next(5, 15), ["Last appraisal"] = rng.Next(7, 15) },
                }));
            }

            if (i % 5 == 2)
            {
                continue; // scored, not yet awarded
            }

            await Try("HR: vacancies awarded", () => api.Post($"/api/hr/vacancies/{id}/award", new { effectiveDate = D(DateOnly.FromDateTime(DateTime.Today).AddDays(30 + i)) }));
        }

        // Separations: resignations, ends of contract and retirements; some cleared and completed.
        var clearance = await Try("HR: clearance templates", () => api.Post("/api/hr/clearance-templates",
            new { companyId = c.Company, name = "All staff", departments = new[] { "Store", "Finance", "ICT" } }));
        string[] reasons = ["Resignation", "EndOfContract", "Retirement", "Resignation", "Redundancy"];
        for (var i = 0; i < 105; i++)
        {
            var employee = staff[145 + i];
            if (!pay.TryGetValue(employee, out var p))
            {
                continue;
            }

            var last = new DateOnly(2026, 11, 30).AddDays(i % 40);
            var started = await Try("HR: separations", () => api.Post("/api/hr/separations", new
            {
                employeeId = employee, noticeDate = D(last.AddDays(-30)), reason = reasons[i % reasons.Length], lastWorkingDay = D(last), monthlyWage = p.Base,
                templateId = clearance?.Id(),
            }));
            if (started is not { } s || i % 4 == 3)
            {
                continue; // a draft
            }

            var submitted = await Try("HR: separations in clearance", () => api.Post($"/api/hr/separations/{s.Id()}/submit"));
            if (submitted is not { } sub || i % 4 == 2)
            {
                continue;
            }

            foreach (var item in sub.GetProperty("clearance").EnumerateArray())
            {
                await Try("HR: clearance", () => api.Post($"/api/hr/separations/{s.Id()}/clear", new { department = item.Str("department"), remark = "Nothing outstanding" }));
            }

            if (i % 4 == 0)
            {
                await Try("HR: separations completed", () => api.Post($"/api/hr/separations/{s.Id()}/complete"));
            }
        }
    }

    private async Task PayrollAsync(DemoContext c)
    {
        log.WriteLine("• Volume: scale revision with back payments, step increases, loans, additional salary, cash parts, overtime and piece work for Hidar");
        var staff = Employees;
        const string hidar = "2026-12-09";

        // A 6% revision of the scale from Meskerem 1, 2019: everyone placed on it gets a new assignment, and the two months already paid become back payments.
        var grades = await api.Get($"/api/payroll/salary-grades?companyId={c.Company}");
        foreach (var g in grades.EnumerateArray())
        {
            await Try("Payroll: scale revised", () => api.Put($"/api/payroll/salary-grades/{g.Id()}", new
            {
                code = g.Str("code"), name = g.Str("name"), rank = g.GetProperty("rank").GetInt32(), isActive = true,
                steps = g.GetProperty("steps").EnumerateArray().Select(s => decimal.Round(s.GetDecimal() * 1.06m, 0)).ToArray(),
            }));
        }

        var applied = await Try("Payroll: scale applied", () => api.Post("/api/payroll/salary-grades/apply", new { companyId = c.Company, fromDate = "2026-09-11" }));
        if (applied is { } ap)
        {
            var count = 0;
            foreach (var row in ap.GetProperty("changed").EnumerateArray())
            {
                if (count++ >= 120)
                {
                    break;
                }

                var employee = row.G("employeeId");
                var assignment = (await api.Get($"/api/payroll/employees/{employee}/assignments")).EnumerateArray().Single(a => a.Str("fromDate") == "2026-09-11");
                await Submit("Payroll: back payments", "/api/payroll/back-payments", new
                {
                    employeeId = employee, assignmentId = assignment.Id(), effectiveFrom = "2026-09-11", effectiveTo = "2026-11-09", payrollDate = hidar,
                    reason = "Salary scale revised by 6% from Meskerem 2019", reference = "Board decision 07/2019",
                });
            }
        }

        await Try("Payroll: step increases", () => api.Post("/api/payroll/salary-grades/step-increase",
            new { companyId = c.Company, fromDate = "2026-11-10", employeeIds = staff.Take(120).ToArray() }));

        for (var i = 0; i < 105; i++)
        {
            await Submit("Payroll: loans", "/api/payroll/loans", new
            {
                companyId = c.Company, employeeId = staff[i], kind = "Loan", component = i % 3 == 0 ? "Salary advance" : "Staff loan", abbreviation = (string?)null,
                principal = (decimal)rng.Next(3, 30) * 1_000m, instalment = (decimal)rng.Next(5, 20) * 100m, startMonth = "2026-11-10",
            }, "/api/payroll/loans");
        }

        (string Component, string Abbreviation, string Type, bool Taxable)[] kinds =
        [
            ("Responsibility allowance", "RESP", "Earning", true), ("Hardship allowance", "HARD", "Earning", true), ("Transport allowance", "TRNS", "Earning", false),
            ("Telephone allowance", "TEL", "Earning", true), ("Canteen deduction", "CANT", "Deduction", false), ("Labour union dues", "UNION", "Deduction", false),
        ];
        for (var i = 0; i < 105; i++)
        {
            var k = kinds[i % kinds.Length];
            var lines = Enumerable.Range(0, 1 + i % 4).Select(j => new { employeeId = staff[(i * 2 + j) % staff.Count], amount = (decimal)rng.Next(2, 15) * 100m, note = (string?)null }).ToArray();
            await Submit("Payroll: additional salary", "/api/payroll/additional-salaries", new
            {
                companyId = c.Company, payrollDate = hidar, component = k.Component, abbreviation = k.Abbreviation, type = k.Type, isTaxable = k.Taxable, lines,
                remark = $"Hidar 2019, batch {i + 1}",
            }, "/api/payroll/additional-salaries");
        }

        var bankPaid = staff.Where((_, k) => k % 25 != 0).Skip(1).ToList();
        for (var i = 0; i < 105; i++)
        {
            var request = await Try("Payroll: cash part of salary", () => api.Post("/api/payroll/distributions", new
            {
                employeeId = bankPaid[i], effectiveFrom = "2026-11-10", effectiveTo = i % 3 == 0 ? null : "2027-07-07", cashAmount = (decimal)rng.Next(5, 30) * 100m,
                reason = "Sends money home in cash",
            }));
            if (request is { } r && i % 6 != 5)
            {
                await Try("Payroll: cash part approved", () => api.Post($"/api/payroll/distributions/{r.Id()}/approve"));
            }
        }

        for (var i = 0; i < 105; i++)
        {
            var day = NotSunday(new DateOnly(2026, 11, 10).AddDays(i % 12));
            await Submit("Payroll: overtime sheets", "/api/payroll/overtime", new
            {
                companyId = c.Company, payrollDate = hidar, remark = $"Hidar 2019, crew {i + 1}",
                lines = new[] { new { employeeId = staff[i], date = D(day), kind = "Day", hours = (decimal)(1 + i % 2), source = (string?)null } },
            }, "/api/payroll/overtime");
        }

        for (var i = 0; i < 105; i++)
        {
            var day = NotSunday(new DateOnly(2026, 11, 10).AddDays(i % 12));
            await Submit("Payroll: piece-work sheets", "/api/payroll/piecework", new
            {
                companyId = c.Company, payrollDate = hidar, remark = $"Hidar 2019, packers {i + 1}",
                lines = new[] { new { employeeId = staff[i], date = D(day), operation = i % 2 == 0 ? "Bagging" : "Packing", quantity = (decimal)rng.Next(100, 600), source = (string?)null } },
            }, "/api/payroll/piecework");
        }
    }

    /// <summary>The bank's statement of the main account for the volume months, from the payments and journals, then matched where it is certain.</summary>
    /// <summary>Requests for quotation in every stage, and the approval rule; last, so the rule never holds up the orders made before it.</summary>
    private async Task QuotationsAsync(DemoContext c)
    {
        log.WriteLine("• Volume: 100 requests for quotation with three quotations compared and awarded; purchase order approval from 100,000 birr");
        var today = DateOnly.FromDateTime(DateTime.Today);
        for (var i = 0; i < 100; i++)
        {
            var date = today.AddDays(-(i % 20));
            var lines = Enumerable.Range(0, 1 + (i % 4)).Select(k => new { itemId = Items[(i * 3 + k * 17) % Items.Count], qty = (decimal)(5 + rng.Next(1, 60)) }).DistinctBy(l => l.itemId).ToArray();
            var invited = Enumerable.Range(0, 3 + (i % 2)).Select(k => Suppliers[(i * 7 + k * 11) % Suppliers.Count]).Distinct().ToArray();
            var rfq = await Try("Buying: requests for quotation", () => api.Post("/api/buying/rfqs", new
            {
                companyId = c.Company, date = D(date), closingDate = D(date.AddDays(7)), requiredBy = D(date.AddDays(30)), supplierIds = invited, lines,
                terms = "Prices in birr excluding VAT, delivered to Adama main store; state validity, delivery time and payment terms.",
            }));
            if (rfq is not { } r || i % 7 == 0)
            {
                continue; // a draft
            }

            var id = r.Id();
            await Try("Buying: requests sent", () => api.Post($"/api/buying/rfqs/{id}/open"));
            var quoting = i % 9 == 4 ? invited.Take(2) : invited; // now and then a supplier does not answer
            foreach (var (supplier, k) in quoting.Select((s, k) => (s, k)))
            {
                await Try("Buying: quotations", () => api.Put($"/api/buying/rfqs/{id}/quotations/{supplier}", new
                {
                    reference = $"PF-{1000 + i * 10 + k}", quotedOn = D(date.AddDays(1 + k)), validUntil = D(today.AddDays(30)), deliveryDays = 3 + rng.Next(0, 20),
                    paymentTerms = k % 2 == 0 ? "Cash on delivery" : "30 days after delivery",
                    prices = lines.Select((l, n) => new { itemId = l.itemId, rate = k == 2 && n == 1 ? (decimal?)null : 100m + rng.Next(0, 3_000) }),
                }));
            }

            if (i % 7 == 1)
            {
                continue; // still taking quotations
            }

            await Try("Buying: requests closed", () => api.Post($"/api/buying/rfqs/{id}/close"));
            if (i % 7 == 2)
            {
                continue; // being compared
            }

            await Try("Buying: requests awarded", () => api.Post($"/api/buying/rfqs/{id}/award", new
            {
                choices = lines.Select(l => new { itemId = l.itemId, supplierId = (Guid?)null, reason = "Fewer than three suppliers quoted this item; the others were asked" }),
            }));
        }

        // Price lists: retail (the default) for every item, agents' prices for a third of the customers, wholesale with quantity breaks, a December promotion.
        var listIds = new Dictionary<string, Guid>();
        foreach (var name in new[] { "Retail", "Agents", "Wholesale" })
        {
            if (await Try("Selling: price lists", () => api.Post("/api/selling/price-lists", new { companyId = c.Company, name, isDefault = name == "Retail" })) is { } pl)
            {
                listIds[name] = pl.Id();
            }
        }

        // The factory's own products at what they sell for (the sales orders of DemoScript), so a quotation from a price list shows a real margin;
        // the bought-in items after them at made-up prices.
        var basePrice = new[] { (Item: c.Flour, Rate: 5_650m), (Item: c.PastaItem, Rate: 1_950m), (Item: c.Bran, Rate: 1_300m) }
            .Concat(Items.Select((item, k) => (Item: item, Rate: 250m + (k * 137 % 3_800)))).ToList();
        if (listIds.TryGetValue("Retail", out var retail))
        {
            await Try("Selling: prices", () => api.Put($"/api/selling/price-lists/{retail}/prices", basePrice.Select(b => new { itemId = b.Item, minQty = 0m, rate = b.Rate, from = (string?)null, to = (string?)null })));
        }

        if (listIds.TryGetValue("Agents", out var agents))
        {
            await Try("Selling: prices", () => api.Put($"/api/selling/price-lists/{agents}/prices", basePrice.Take(60).SelectMany((b, k) => new[]
            {
                new { itemId = b.Item, minQty = 0m, rate = Math.Round(b.Rate * 0.92m, 2), from = (string?)null, to = (string?)null },
                new { itemId = b.Item, minQty = 0m, rate = Math.Round(b.Rate * 0.88m, 2), from = (string?)"2026-12-01", to = (string?)"2026-12-31" },
            })));
            await Try("Selling: price list customers", () => api.Put($"/api/selling/price-lists/{agents}/customers", Customers.Where((_, k) => k % 3 == 0)));
        }

        if (listIds.TryGetValue("Wholesale", out var wholesale))
        {
            await Try("Selling: prices", () => api.Put($"/api/selling/price-lists/{wholesale}/prices", basePrice.Take(80).SelectMany(b => new[]
            {
                new { itemId = b.Item, minQty = 0m, rate = Math.Round(b.Rate * 0.95m, 2), from = (string?)null, to = (string?)null },
                new { itemId = b.Item, minQty = 100m, rate = Math.Round(b.Rate * 0.9m, 2), from = (string?)null, to = (string?)null },
                new { itemId = b.Item, minQty = 500m, rate = Math.Round(b.Rate * 0.85m, 2), from = (string?)null, to = (string?)null },
            })));
            await Try("Selling: price list customers", () => api.Put($"/api/selling/price-lists/{wholesale}/customers", Customers.Where((_, k) => k % 3 == 1)));
        }

        // Sales quotations (pro-forma invoices) to customers and prospects: sent, accepted into orders, lost, some expired.
        string[] prospects = ["Hawassa Bakery", "Dire Dawa Food Complex", "Mekelle Pasta Factory", "Jimma Supermarket", "Bahir Dar Hotel", "Gondar University Cafeteria"];
        for (var i = 0; i < 100; i++)
        {
            var date = today.AddDays(-(i % 45));
            var lines = Enumerable.Range(0, 1 + (i % 3)).Select(k => new { itemId = Items[(i * 5 + k * 13) % Items.Count], qty = (decimal)(10 + rng.Next(1, 200)),
                rate = (decimal)(200 + rng.Next(0, 4_000)), discountPercent = (decimal?)(k == 0 && i % 4 == 0 ? 5m : 0m) }).DistinctBy(l => l.itemId).ToArray();
            var quotation = await Try("Selling: quotations", () => api.Post("/api/selling/quotations", new
            {
                companyId = c.Company, date = D(date), customerId = i % 6 == 5 ? (Guid?)null : Customers[i % Customers.Count], prospectName = i % 6 == 5 ? prospects[i % prospects.Length] : null,
                validUntil = D(date.AddDays(i % 10 == 3 ? 10 : 30)), lines, deliveryTerms = "Delivered to the buyer's store within 7 days of the order",
                paymentTerms = i % 2 == 0 ? "50% advance, the rest on delivery" : "Cash on delivery",
            }));
            if (quotation is not { } q || i % 8 == 0)
            {
                continue; // a draft
            }

            var qid = q.Id();
            await Try("Selling: quotations sent", () => api.Post($"/api/selling/quotations/{qid}/send"));
            if (i % 6 == 5 || i % 8 == 1 || date.AddDays(i % 10 == 3 ? 10 : 30) < today)
            {
                continue; // awaiting the customer, or expired
            }

            if (i % 5 == 2)
            {
                await Try("Selling: quotations lost", () => api.Post($"/api/selling/quotations/{qid}/lost", new { reason = i % 2 == 0 ? "A competitor offered a lower price" : "The customer postponed the purchase" }));
            }
            else
            {
                await Try("Selling: quotations accepted", () => api.Post($"/api/selling/quotations/{qid}/accept", new { deliveryDate = D(today.AddDays(7)) }));
            }
        }

        // Customer advances: a deposit on submitted sales orders (VAT included), about half set against the customer's open invoice.
        var salesOrders = (await api.Get($"/api/selling/sales-orders?companyId={c.Company}&from={D(today.AddDays(-60))}&to={D(today)}")).EnumerateArray()
            .Where(o => o.Str("status") == "Submitted").Take(100).ToList();
        var openInvoices = (await api.Get($"/api/accounting/invoices?companyId={c.Company}&kind=Sales&from={D(today.AddDays(-60))}&to={D(today)}")).EnumerateArray()
            .Where(i => i.Str("status") == "Submitted" && !i.GetProperty("isReturn").GetBoolean() && i.GetProperty("outstanding").GetDecimal() > 0m).ToList();
        foreach (var (o, k) in salesOrders.Select((o, k) => (o, k)))
        {
            var deposit = Math.Round(o.GetProperty("netTotal").GetDecimal() * 1.15m * (k % 3 == 0 ? 0.5m : 0.3m), 2);
            var advance = await Try("Accounting: customer advances", () => api.Post("/api/accounting/advances", new
            {
                companyId = c.Company, customerId = o.GetProperty("customerId").GetGuid(), postingDate = D(today.AddDays(-(k % 15))), amount = deposit,
                reference = $"CBE transfer {50_000 + k * 37}", orderReference = o.Str("number"),
            }));
            var invoice = openInvoices.FirstOrDefault(i => i.GetProperty("partyId").GetGuid() == o.GetProperty("customerId").GetGuid());
            if (advance is { } adv && k % 2 == 0 && invoice.ValueKind == JsonValueKind.Object)
            {
                await Try("Accounting: advances set against invoices", () => api.Post($"/api/accounting/advances/{adv.Id()}/apply", new { invoiceId = invoice.Id(), postingDate = D(today) }));
            }
        }

        // Returns: part of what customers received comes back, and damaged goods go back to suppliers, against their orders.
        foreach (var o in (await api.Get($"/api/selling/sales-orders?companyId={c.Company}&from={D(today.AddDays(-120))}&to={D(today)}")).EnumerateArray()
                     .Where(o => o.Str("status") == "Submitted" && o.GetProperty("lines").EnumerateArray().Any(l => l.GetProperty("deliveredQty").GetDecimal() >= 2m)).Take(50))
        {
            var l = o.GetProperty("lines").EnumerateArray().First(x => x.GetProperty("deliveredQty").GetDecimal() >= 2m);
            await Try("Stock: goods back from customers", async () =>
            {
                var entry = await api.Post("/api/stock/entries", new
                {
                    companyId = c.Company, purpose = "Receipt", postingDate = D(today), partyId = o.GetProperty("customerId").GetGuid(), reference = o.Str("number"), isReturn = true,
                    remark = "Damaged in transport; returned by the customer",
                    lines = new[] { new { itemId = l.GetProperty("itemId").GetGuid(), qty = Math.Max(1m, Math.Floor(l.GetProperty("deliveredQty").GetDecimal() / 5m)), rate = (decimal?)null,
                        targetWarehouseId = l.TryGetProperty("warehouseId", out var w) && w.ValueKind == JsonValueKind.String ? w.GetGuid() : c.Spares } },
                });
                return await api.Post($"/api/stock/entries/{entry.Id()}/submit");
            });
        }

        foreach (var o in (await api.Get($"/api/buying/purchase-orders?companyId={c.Company}&from={D(today.AddDays(-120))}&to={D(today)}")).EnumerateArray()
                     .Where(o => o.Str("status") == "Submitted" && o.GetProperty("lines").EnumerateArray().Any(l => l.GetProperty("receivedQty").GetDecimal() >= 2m)).Take(50))
        {
            var l = o.GetProperty("lines").EnumerateArray().First(x => x.GetProperty("receivedQty").GetDecimal() >= 2m);
            await Try("Stock: goods back to suppliers", async () =>
            {
                var entry = await api.Post("/api/stock/entries", new
                {
                    companyId = c.Company, purpose = "Issue", postingDate = D(today), partyId = o.GetProperty("supplierId").GetGuid(), reference = o.Str("number"), isReturn = true,
                    remark = "Below specification; returned to the supplier",
                    lines = new[] { new { itemId = l.GetProperty("itemId").GetGuid(), qty = Math.Max(1m, Math.Floor(l.GetProperty("receivedQty").GetDecimal() / 10m)),
                        sourceWarehouseId = l.TryGetProperty("warehouseId", out var w) && w.ValueKind == JsonValueKind.String ? w.GetGuid() : c.Spares } },
                });
                return await api.Post($"/api/stock/entries/{entry.Id()}/submit");
            });
        }

        await Try("Buying: approval rule", () => api.Put("/api/buying/approval-policy", new { companyId = c.Company, threshold = 100_000m }));
        var orders = (await api.Get($"/api/buying/purchase-orders?companyId={c.Company}&from={D(today.AddDays(-25))}&to={D(today)}")).EnumerateArray()
            .Where(o => o.Str("status") == "Draft" && o.TryGetProperty("rfqNumber", out var n) && n.ValueKind == JsonValueKind.String).ToList();
        foreach (var (o, k) in orders.Select((o, k) => (o, k)).Where(x => x.k % 3 != 2))
        {
            await Try("Buying: awarded orders submitted", () => api.Post($"/api/buying/purchase-orders/{o.Id()}/submit"));
        }
    }

    private async Task BankStatementAsync(DemoContext c)
    {
        log.WriteLine("• Volume: bank statement imported and auto-matched");
        var banks = await api.Get($"/api/accounting/bank-accounts?companyId={c.Company}");
        var main = banks.EnumerateArray().First(b => b.Str("ledgerAccountCode") == c.Bank).Id();
        var lines = bankMoves.OrderBy(m => m.Date).Select(m => new { date = D(m.Date), description = m.Description, reference = m.Reference, amount = m.Amount, balance = (decimal?)null }).ToArray();
        var imported = await Try("Accounting: bank statement import", () => api.Post($"/api/accounting/bank-accounts/{main}/statement", new { lines }));
        if (imported is { } i)
        {
            counts["Accounting: bank statement lines"] = (i.GetProperty("imported").GetInt32(), 0);
        }

        for (var month = new DateOnly(2026, 7, 1); month <= new DateOnly(2026, 11, 1); month = month.AddMonths(1))
        {
            await Try("Accounting: auto-match runs", () => api.Post($"/api/accounting/bank-accounts/{main}/auto-match?from={D(month)}&to={D(month.AddMonths(1).AddDays(-1))}"));
        }
    }
}
