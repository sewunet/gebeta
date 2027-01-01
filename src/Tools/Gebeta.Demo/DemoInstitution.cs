using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// The SACCO and MFI demo (docs/demo-data.md, docs/institutions.md): two institutions, each loaded into its own database, served by one installation
/// with a Keycloak realm each. Both names are made up. Members (clients of the MFI) are kept in Savings and Loans: their compulsory and voluntary
/// savings with deposits and withdrawals at the counter, loans applied for, approved, paid out and repaid (some late, one repaid early, one
/// corrected under a new number), interest on savings less 5% tax, and the provision for loan losses; every movement reaches the books at the
/// member's branch. Around them: staff and payroll, the asset register, letters and, for the MFI, the loan officers' motorcycles. Fiscal year
/// 2019 E.C. from Hamle 1, 2018 (8 July 2026); the accounts were taken on that day, and the books run to the end of Hidar 2019 (9 December 2026).
/// </summary>
internal static class DemoInstitution
{
    private const decimal Penalty = 0.365m; // the group loan's penalty a year on what is late, after three days of grace
    private const int Grace = 3;

    /// <summary>One institution of the demo. <paramref name="Member"/>: what its customers are called (members of a SACCO, clients of an MFI).</summary>
    private sealed record Profile(
        string Key, string Name, string Abbreviation, string LegalForm, string Tin, string Licence, string Member, string Town,
        (string Code, string Name, bool Lends)[] Branches, int Members, decimal Rent, (string Account, decimal Debit, decimal Credit)[] Opening,
        (string First, string Father, string Grandfather, string Gender, string Joined, decimal Base, string Designation, string Department, int Branch)[] Staff,
        (string Description, string Category, string InUse, decimal Cost, decimal Opening, string Tag, int Branch)[] Assets,
        (int DaysAgo, string Sender, string Reference, string Subject, string To, int? ReplyIn)[] Letters);

    // Ethiopian month ends of FY 2019 so far: Hamle, Nehase (with Pagume), Meskerem, Tikimt, Hidar.
    private static readonly (string End, string Month)[] Months =
        [("2026-08-06", "Hamle"), ("2026-09-10", "Nehase and Pagume"), ("2026-10-10", "Meskerem"), ("2026-11-09", "Tikimt"), ("2026-12-09", "Hidar")];

    private static readonly Profile Sacco = new(
        "sacco", "Selam Teachers' Savings and Credit Cooperative Society Ltd.", "STS", "Cooperative", "0090000301", "AA/COOP/SACCO/1187", "member", "Addis Ababa",
        [("HO", "Head office, Arada", true), ("YEKA", "Yeka service centre", true)],
        Members: 36, Rent: 38_000m,
        Opening:
        [
            ("BANK", 4_200_000m, 0m), ("1110", 80_000m, 0m), ("1500", 1_200_000m, 0m), ("1590", 0m, 360_000m), ("3900", 0m, 3_200_000m), ("3200", 0m, 1_920_000m),
        ],
        Staff:
        [
            ("Mesfin", "Alemu", "Tadesse", "Male", "2019-09-02", 24_000m, "Manager", "Management", 0),
            ("Rahel", "Bekele", "Haile", "Female", "2020-02-10", 17_500m, "Accountant", "Finance", 0),
            ("Henok", "Tesfaye", "Mengistu", "Male", "2021-07-12", 13_000m, "Loan officer", "Credit and savings", 0),
            ("Bethlehem", "Girma", "Ayalew", "Female", "2022-03-07", 12_500m, "Loan officer", "Credit and savings", 1),
            ("Mekdes", "Worku", "Abebe", "Female", "2023-01-16", 9_000m, "Teller", "Credit and savings", 0),
            ("Natnael", "Assefa", "Kebede", "Male", "2024-09-02", 8_500m, "Teller", "Credit and savings", 1),
        ],
        Assets:
        [
            ("Office furniture and fittings", "FURN", "2023-07-08", 400_000m, 120_000m, "STS-F-001", 0),
            ("Computers and the core-banking server", "IT", "2024-01-09", 500_000m, 200_000m, "STS-IT-001", 0),
            ("Strong-room safe", "FURN", "2024-07-08", 300_000m, 40_000m, "STS-F-002", 1),
        ],
        Letters:
        [
            (20, "Addis Ababa Cooperative Agency", "AACA/AUD/2219", "Audit of the accounts for 2018 E.C. and the general assembly", "FIN", -4),
            (12, "Yeka Sub-City Education Office", "YSE/HR/0871", "Deduction of members' savings and loan repayments from teachers' salaries", "CREDIT", 8),
            (5, "Commercial Bank of Ethiopia, Arada branch", "CBE/ARD/5512", "New signatories on the society's accounts", "GM", null),
        ]);

    private static readonly Profile Mfi = new(
        "mfi", "Kidan Microfinance Institution S.C.", "KMF", "ShareCompany", "0090000401", "NBE/MFI/071/2016", "client", "Adama",
        [("HO", "Head office, Adama", false), ("ADM", "Adama branch", true), ("HWS", "Hawassa branch", true), ("SHA", "Shashemene branch", true), ("BATU", "Batu branch", true)],
        Members: 60, Rent: 45_000m,
        Opening:
        [
            ("BANK", 18_000_000m, 0m), ("1110", 250_000m, 0m), ("1500", 9_800_000m, 0m), ("1590", 0m, 3_100_000m), ("2600", 0m, 10_000_000m), ("3100", 0m, 12_000_000m), ("3200", 0m, 2_950_000m),
        ],
        Staff:
        [
            ("Abraham", "Lemma", "Gebre", "Male", "2016-08-01", 42_000m, "Chief executive officer", "Management", 0),
            ("Tsion", "Mekonnen", "Wolde", "Female", "2018-11-12", 31_000m, "Finance manager", "Finance", 0),
            ("Yohannes", "Desta", "Alemayehu", "Male", "2019-04-15", 26_000m, "Credit and risk manager", "Credit", 0),
            ("Lidya", "Hailu", "Tefera", "Female", "2020-06-08", 21_000m, "Branch manager", "Branches", 1),
            ("Ermias", "Tadesse", "Gudeta", "Male", "2020-10-05", 21_000m, "Branch manager", "Branches", 2),
            ("Chaltu", "Bekele", "Dinsa", "Female", "2021-09-13", 12_500m, "Loan officer", "Branches", 1),
            ("Abdi", "Mohammed", "Ali", "Male", "2022-02-14", 12_000m, "Loan officer", "Branches", 2),
            ("Tigist", "Ayele", "Mamo", "Female", "2022-08-22", 12_000m, "Loan officer", "Branches", 3),
            ("Kebede", "Tolosa", "Fayisa", "Male", "2023-03-06", 11_500m, "Loan officer", "Branches", 4),
            ("Hanna", "Getachew", "Shiferaw", "Female", "2024-01-08", 8_500m, "Cashier", "Branches", 1),
        ],
        Assets:
        [
            ("Motorcycles for loan officers, TVS HLX 125 (12)", "MOTO", "2023-07-08", 1_800_000m, 900_000m, "KMF-M-001", 0),
            ("Toyota Hilux, supervision car, 3-B21907 OR", "VEH", "2024-07-08", 3_200_000m, 1_200_000m, "KMF-V-001", 0),
            ("Branch furniture and counters (4 branches)", "FURN", "2022-07-08", 1_600_000m, 500_000m, "KMF-F-001", 0),
            ("Computers and core-banking servers", "IT", "2025-01-08", 2_400_000m, 400_000m, "KMF-IT-001", 0),
            ("Standby generators (4 branches)", "FURN", "2025-07-08", 800_000m, 100_000m, "KMF-G-001", 0),
        ],
        Letters:
        [
            (22, "National Bank of Ethiopia, Microfinance Supervision", "NBE/MFSD/3310", "Quarterly report on the loan portfolio and loan loss provisions", "FIN", -7),
            (15, "Oromia Cooperative and Microfinance Forum", "OCMF/0412", "Training for loan officers on group lending, Tir 2019", "CREDIT", 10),
            (8, "Hawassa City Administration, Trade Office", "HCA/TR/7745", "Renewal of the Hawassa branch's business licence", "GM", 14),
            (3, "Development Bank of Ethiopia", "DBE/WS/1209", "Second tranche of the wholesale loan for on-lending", "FIN", 6),
        ]);

    /// <summary>Loads <paramref name="key"/> (<c>sacco</c> or <c>mfi</c>) into the database the demo host opens, which must hold no company with its abbreviation.</summary>
    public static async Task<string> LoadAsync(Api api, TextWriter log, string key)
    {
        var p = key switch
        {
            "sacco" => Sacco,
            "mfi" => Mfi,
            _ => throw new InvalidOperationException($"No demo institution '{key}': give sacco or mfi."),
        };
        if ((await api.Get("/api/core/companies")).EnumerateArray().Any(c => c.Str("abbreviation") == p.Abbreviation))
        {
            throw new InvalidOperationException($"{p.Name} ({p.Abbreviation}) is already in this database; nothing was changed.");
        }

        void Step(string text) => log.WriteLine($"• {text}");

        Step("Company, chart of accounts for savings and loans, branches, bank accounts and opening balances (cash, assets, borrowings and equity)");
        var id = (await api.Post("/api/core/companies", new { name = p.Name, abbreviation = p.Abbreviation, legalForm = p.LegalForm, tin = p.Tin, tradeLicenseNumber = p.Licence })).Id();
        await api.PostIfNew($"/api/accounting/companies/{id}/chart", new { });
        await api.Post($"/api/microfinance/companies/{id}/accounts"); // loan portfolio, provision, savings, share capital, interest, fee, penalty and recovery income, expenses
        foreach (var (code, name, parent) in new[]
        {
            ("2600", "Borrowings for On-lending", "2000"), ("6810", "Interest Expense on Borrowings", "6000"),
        })
        {
            await api.Post("/api/accounting/accounts", new { companyId = id, code, name, parentCode = parent });
        }

        var branches = new List<Guid>();
        foreach (var (code, name, _) in p.Branches)
        {
            branches.Add((await api.Post("/api/core/cost-centers", new { companyId = id, code, name })).Id());
        }

        var bank = (await api.Post("/api/accounting/bank-accounts", new
        {
            companyId = id, name = "Main current account", bankName = "Commercial Bank of Ethiopia", accountNumber = $"1000{p.Tin[^6..]}891",
        })).Str("ledgerAccountCode");
        await api.Post("/api/accounting/opening-balances", new
        {
            companyId = id, date = "2026-07-07", remark = $"Balances on 30 Sene 2018 from the {p.Member} ledger of the core-banking system",
            lines = p.Opening.Select(l => new { accountCode = l.Account == "BANK" ? bank : l.Account, debit = l.Debit, credit = l.Credit }).ToArray(),
        });

        Step("Staff, salary structure and payroll profiles");
        var structure = await api.Post("/api/payroll/structures", new { companyId = id, name = "Standard staff" });
        var staff = new List<(Guid Id, string Name)>();
        var n = 0;
        foreach (var s in p.Staff)
        {
            n++;
            var e = await api.Post("/api/core/employees", new
            {
                companyId = id, firstName = s.First, fatherName = s.Father, grandfatherName = s.Grandfather, gender = s.Gender, dateOfJoining = s.Joined, tin = $"{p.Tin[..7]}1{n:D2}",
            });
            staff.Add((e.Id(), $"{s.First} {s.Father}"));
            await api.Post($"/api/hr/employees/{e.Id()}/jobs", new
            {
                fromDate = s.Joined, designation = s.Designation, department = s.Department, location = p.Branches[s.Branch].Name, reason = "Hire",
            });
            await api.Post("/api/payroll/assignments", new { employeeId = e.Id(), structureId = structure.Id(), @base = s.Base, fromDate = s.Joined });
            await api.Put($"/api/payroll/employees/{e.Id()}/profile", new
            {
                paymentMethod = "BankTransfer", bankName = "Commercial Bank of Ethiopia", bankAccountNumber = $"10007{p.Tin[^3..]}{n:D5}", pensionNumber = $"POESSA-{p.Tin[^3..]}{n:D3}",
                costCenterId = branches[s.Branch],
            });
        }

        Step("Running costs by Ethiopian month: rent of the offices and interest on borrowings");
        async Task Journal(string date, string remark, params (string Account, decimal Debit, decimal Credit, int Branch)[] lines)
        {
            var draft = await api.Post("/api/accounting/journals", new
            {
                companyId = id, postingDate = date, remark,
                lines = lines.Select(l => new { accountCode = l.Account == "BANK" ? bank : l.Account, debit = l.Debit, credit = l.Credit, description = (string?)null, costCenterId = branches[l.Branch] }).ToArray(),
            });
            await api.Post($"/api/accounting/journals/{draft.Id()}/submit");
        }

        foreach (var (end, month) in Months)
        {
            await Journal(end, $"{month} 2019: rent of the offices", [.. p.Branches.Select((_, i) => ("6200", p.Rent, 0m, i)), ("BANK", 0m, p.Rent * p.Branches.Length, 0)]);
            if (month == "Meskerem" && p.Opening.Any(l => l.Account == "2600"))
            {
                await Journal(end, "Interest on the wholesale borrowings, Hamle to Meskerem 2019", ("6810", 350_000m, 0m, 0), ("BANK", 0m, 350_000m, 0));
            }
        }

        Step("Payroll: Meskerem, Tikimt and Hidar 2019");
        foreach (var (start, finish) in new[] { ("2026-09-11", "2026-10-10"), ("2026-10-11", "2026-11-09"), ("2026-11-10", "2026-12-09") })
        {
            var run = await api.Post("/api/payroll/runs", new { companyId = id, periodStart = start, periodEnd = finish });
            await api.Post($"/api/payroll/runs/{run.Id()}/generate");
            await api.Post($"/api/payroll/runs/{run.Id()}/submit");
        }

        Step("Fixed assets: the register and depreciation Hamle to Hidar 2019");
        var categories = new Dictionary<string, Guid>();
        foreach (var (code, name, life, taxClass) in new[]
        {
            ("FURN", "Furniture, fittings and equipment", 120, "OtherBusinessAssets"), ("IT", "Computers and servers", 48, "ComputersAndSoftware"),
            ("VEH", "Vehicles", 96, "OtherBusinessAssets"), ("MOTO", "Motorcycles", 60, "OtherBusinessAssets"),
        })
        {
            if (p.Assets.Any(a => a.Category == code))
            {
                categories[code] = (await api.Post("/api/assets/categories", new { companyId = id, category = new { code, name, method = "StraightLine", usefulLifeMonths = life, taxClass } })).Id();
            }
        }

        foreach (var a in p.Assets)
        {
            var draft = await api.Post("/api/assets/assets", new
            {
                companyId = id, description = a.Description, categoryId = categories[a.Category], availableForUse = a.InUse, cost = a.Cost, residualValue = 0m,
                openingAccumulatedDepreciation = a.Opening, tagNumber = a.Tag, location = p.Branches[a.Branch].Name, purchaseReference = "Opening register",
            });
            await api.Post($"/api/assets/assets/{draft.Id()}/submit");
        }

        foreach (var (end, _) in Months)
        {
            await api.Post("/api/assets/depreciation", new { companyId = id, date = end });
        }

        Step("Letters that came in, with the departments that answer them");
        var me = (await api.Get("/api/me")).Id();
        var departments = new Dictionary<string, Guid>();
        foreach (var (code, name, amharic) in new[]
        {
            ("GM", "Manager's office", "የሥራ አስኪያጅ ጽሕፈት ቤት"), ("FIN", "Finance", "ፋይናንስ"), ("CREDIT", p.Member == "member" ? "Credit and savings" : "Credit and risk", "ብድርና ቁጠባ"),
        })
        {
            departments[code] = (await api.Post("/api/core/departments", new { companyId = id, code, name, nameAmharic = amharic, managerId = me })).Id();
        }

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3)).DateTime);
        string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var l in p.Letters)
        {
            var on = today.AddDays(-l.DaysAgo);
            var letter = (await api.Post("/api/letters/incoming", new
            {
                companyId = id,
                letter = new
                {
                    senderName = l.Sender, senderReference = l.Reference, letterDate = D(on.AddDays(-2)), subject = l.Subject, receivedOn = D(on), channel = "Hand", urgency = "Normal",
                    confidential = false, replyBy = l.ReplyIn is { } days ? D(today.AddDays(days)) : null, enclosures = 0, notes = (string?)null,
                },
            })).Id();
            await api.Post($"/api/letters/incoming/{letter}/dispatch", new
            {
                to = new { departmentId = departments[l.To] }, copies = Array.Empty<object>(), replyBy = l.ReplyIn is { } d2 ? D(today.AddDays(d2)) : null, note = (string?)null,
            });
        }

        Step($"{(p.Member == "member" ? "Members" : "Clients")}: savings, loans, repayments, interest on savings and the provision for loan losses");
        var officers = p.Branches.Select((_, b) => p.Staff.Select((x, i) => (x, i)).Where(x => x.x.Designation == "Loan officer" && x.x.Branch == b).Select(x => (Guid?)staff[x.i].Id)
            .FirstOrDefault()).ToArray();
        var book = await MembersAsync(api, p, id, branches, officers, bank, today);

        var fleet = p.Key == "mfi" ? await MotorcyclesAsync(api, id, staff, today) : "";
        return $"Loaded {p.Name}: {p.Branches.Length} branches, {book}, {p.Staff.Length} staff with three payroll months, "
            + $"{p.Assets.Length} assets and {p.Letters.Length} letters{fleet}.";
    }

    private static readonly string[] Women = ["Almaz", "Tigist", "Meseret", "Hirut", "Selamawit", "Aster", "Genet", "Mulu", "Tsehay", "Frehiwot", "Bizunesh", "Zewditu",
        "Lemlem", "Yeshi", "Chaltu", "Bontu", "Hawi", "Kedija", "Seble", "Etenesh"];

    private static readonly string[] Men = ["Dawit", "Tesfaye", "Girma", "Solomon", "Biniyam", "Yonas", "Kassahun", "Abebe", "Getachew", "Tamirat", "Lencho", "Gemechu",
        "Ahmed", "Dereje", "Fikru", "Mulugeta", "Wondimu", "Elias", "Tadesse", "Berhanu"];

    private static readonly string[] Fathers = ["Bekele", "Alemu", "Haile", "Tadesse", "Wolde", "Gebre", "Mekonnen", "Desta", "Ayana", "Tolosa", "Kebede", "Abdi", "Negash",
        "Mamo", "Shiferaw", "Asfaw", "Gudeta", "Dinsa", "Lemma", "Yimer", "Tefera", "Hailu", "Worku", "Feyisa"];

    /// <summary>
    /// The members and what they did since the accounts were taken on (Hamle 1, 2018 E.C.): a first deposit of savings, the monthly compulsory saving
    /// (deducted from teachers' salaries at the SACCO, paid at the group meeting at the MFI), voluntary deposits and withdrawals, and loans with a
    /// guarantor, repaid on each due date up to today, except for a few who pay late or stopped paying, and one who repaid early. Interest on savings
    /// is posted for the first quarter and the provision brought to what the loan classes require; at the MFI the worst loan is written off.
    /// </summary>
    private static async Task<string> MembersAsync(Api api, Profile p, Guid company, List<Guid> branches, Guid?[] officers, string bank, DateOnly today)
    {
        var sacco = p.Key == "sacco";
        string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var takeOn = new DateOnly(2026, 7, 8);
        decimal Round(decimal amount, decimal to = 100m) => Math.Round(amount / to, 0, MidpointRounding.AwayFromZero) * to;

        var compulsoryProduct = (await api.Post("/api/microfinance/savings-products", new
        {
            companyId = company, code = "CMP", name = sacco ? "Compulsory monthly saving" : "Compulsory group saving", kind = "Compulsory", annualRate = sacco ? 0.07m : 0.05m, minimumBalance = 0m,
        })).Id();
        var voluntaryProduct = (await api.Post("/api/microfinance/savings-products", new
        {
            companyId = company, code = "VOL", name = "Voluntary saving", kind = "Voluntary", annualRate = 0.07m, minimumBalance = sacco ? 100m : 50m,
        })).Id();
        var loanProducts = sacco
            ? new[]
            {
                (await api.Post("/api/microfinance/loan-products", new { companyId = company, code = "GEN", name = "General purpose loan", annualRate = 0.12m, method = "DecliningBalance",
                    minAmount = 5_000m, maxAmount = 500_000m, maxTermMonths = 36, serviceFeeRate = 0.01m, requiredSavingsRate = 0.25m, guarantorsRequired = 1,
                    maxDebtServiceRatio = 0.40m, minMembershipMonths = 6 })).Id(),
                (await api.Post("/api/microfinance/loan-products", new { companyId = company, code = "EMG", name = "Emergency loan", annualRate = 0.10m, method = "Flat",
                    minAmount = 1_000m, maxAmount = 20_000m, maxTermMonths = 6, serviceFeeRate = 0m, requiredSavingsRate = 0m, guarantorsRequired = 0,
                    minMembershipMonths = 3 })).Id(),
            }
            : new[]
            {
                (await api.Post("/api/microfinance/loan-products", new { companyId = company, code = "GRP", name = "Group loan", annualRate = 0.20m, method = "Flat",
                    minAmount = 3_000m, maxAmount = 60_000m, maxTermMonths = 12, serviceFeeRate = 0.015m, requiredSavingsRate = 0.10m, guarantorsRequired = 1,
                    penaltyRate = Penalty, penaltyGraceDays = Grace, minMembershipMonths = 3 })).Id(),
                (await api.Post("/api/microfinance/loan-products", new { companyId = company, code = "MSE", name = "Small business loan", annualRate = 0.18m, method = "DecliningBalance",
                    minAmount = 20_000m, maxAmount = 300_000m, maxTermMonths = 24, serviceFeeRate = 0.02m, requiredSavingsRate = 0.20m, guarantorsRequired = 1,
                    maxDebtServiceRatio = 0.50m, minMembershipMonths = 6 })).Id(),
            };

        var fixedProduct = sacco ? Guid.Empty : (await api.Post("/api/microfinance/savings-products", new
        {
            companyId = company, code = "FTD", name = "Fixed deposit, 12 months", kind = "FixedTerm", annualRate = 0.09m, minimumBalance = 10_000m, termMonths = 12, earlyRate = 0.04m,
        })).Id();

        // Reminders by text message each morning, in the member's language; members' shares at the SACCO, ten at least.
        var settings = JsonSerializer.Deserialize<Dictionary<string, object?>>((await api.Get($"/api/microfinance/settings?companyId={company}")).GetRawText())!;
        settings["remindersEnabled"] = true;
        settings["smsSignature"] = sacco ? "Selam SACCO" : "Kidan MFI";
        settings["minimumShares"] = sacco ? 10 : 0;
        // Who may borrow: the member's particulars recorded, the shares held (ten at the SACCO), no other loan late, at most two loans at once.
        settings["eligibility"] = new { requireKyc = true, requireMinimumShares = true, maxDaysInArrears = 0, maxOpenLoans = 2 };
        // Each application is appraised and its agreement signed before the payout; large loans go to the credit committee. The demo signs in as one
        // administrator, so the maker-checker rule is relaxed here: an institution keeps it on and gives appraisal and approval to different people.
        settings["approval"] = new { requireAppraisal = true, allowSelfApproval = true, committeeThreshold = sacco ? 100_000m : 50_000m, requireSignedAgreement = true };
        await api.Put("/api/microfinance/settings", settings);

        var lending = p.Branches.Select((b, i) => (b, i)).Where(x => x.b.Lends).Select(x => x.i).ToArray();
        var members = new List<(Guid Id, int Branch, Guid Compulsory, Guid Voluntary)>();
        for (var i = 0; i < p.Members; i++)
        {
            var woman = i % 5 != 2 && (sacco ? i % 2 == 0 : i % 4 != 3); // most MFI clients are women
            var first = (woman ? Women : Men)[(i * 7) % 20];
            var branch = lending[i % lending.Length];
            var member = (await api.Post("/api/microfinance/members", new
            {
                companyId = company, firstName = first, fatherName = Fathers[(i * 5 + 3) % Fathers.Length], grandfatherName = Fathers[(i * 11 + 1) % Fathers.Length],
                gender = woman ? "Female" : "Male", dateOfBirth = D(new DateOnly(1972 + i % 28, 1 + i % 12, 1 + i % 27)), phone = $"09{11 + i % 80:D2}{(i * 7919) % 1_000_000:D6}",
                nationalId = $"FAN-{p.Tin[^3..]}{i + 1:D5}", address = sacco ? $"Yeka, woreda {1 + i % 13}" : $"{p.Branches[branch].Name.Replace(" branch", "", StringComparison.Ordinal)}, kebele {1 + i % 9:D2}",
                branchId = branches[branch], joinedOn = D(takeOn.AddYears(-(1 + i % 6)).AddDays(i * 3)), language = i % 7 == 3 ? "en" : "am",
                employer = sacco ? $"{(i % 3 == 0 ? "Kokebe Tsibah" : i % 3 == 1 ? "Yeka Ketema" : "Entoto Amba")} {(i % 2 == 0 ? "primary" : "secondary")} school" : null,
                groupName = sacco ? null : $"{p.Branches[branch].Name.Replace(" branch", "", StringComparison.Ordinal)} women traders, group {1 + i / (lending.Length * 3)}",
            })).Id();
            var compulsory = (await api.Post("/api/microfinance/savings-accounts", new { memberId = member, productId = compulsoryProduct, openedOn = D(takeOn) })).Id();
            var voluntary = (await api.Post("/api/microfinance/savings-accounts", new { memberId = member, productId = voluntaryProduct, openedOn = D(takeOn) })).Id();
            members.Add((member, branch, compulsory, voluntary));
        }

        var counter = 0;
        Task<JsonElement> Save(Guid account, string kind, DateOnly on, decimal amount, string? reference = null, Guid? amends = null) =>
            api.Post("/api/microfinance/savings-transactions", new
            {
                accountId = account, kind, date = D(on), amount, cashAccountCode = bank, reference = reference ?? $"{(kind == "Deposit" ? "DS" : "WS")}-{++counter:D5}", amendedFromId = amends,
            });

        // Savings: what each member had saved when the accounts were taken on, then the month's compulsory saving and voluntary deposits and withdrawals.
        var monthDays = Months.Select(m => DateOnly.Parse(m.End, CultureInfo.InvariantCulture)).ToArray();
        var compulsoryHeld = new decimal[p.Members];
        for (var i = 0; i < p.Members; i++)
        {
            var m = members[i];
            var brought = sacco ? Round(12_000m + (i * 3_700m % 30_000m), 500m) : Round(1_500m + (i * 900m % 6_000m), 50m);
            await Save(m.Compulsory, "Deposit", takeOn, brought, "Taken on from the old savings ledger");
            var held = sacco ? Round(4_000m + (i * 2_300m % 25_000m), 100m) : Round(500m + (i * 450m % 4_000m), 50m);
            await Save(m.Voluntary, "Deposit", takeOn, held, "Taken on from the old savings ledger");
            compulsoryHeld[i] = brought;
            var monthly = sacco ? 500m + (i % 4) * 250m : 100m + (i % 3) * 50m;
            for (var k = 0; k < monthDays.Length; k++)
            {
                if (monthDays[k] > today)
                {
                    break;
                }

                await Save(m.Compulsory, "Deposit", monthDays[k], monthly, sacco ? $"Payroll deduction, {Months[k].Month}" : $"Group meeting, {Months[k].Month}");
                compulsoryHeld[i] += monthly;
                if ((i + k) % 3 == 0)
                {
                    var deposit = Round((sacco ? 1_500m : 300m) * (1 + (i + k) % 4));
                    await Save(m.Voluntary, "Deposit", monthDays[k].AddDays(-6), deposit);
                    held += deposit;
                }

                if ((i + k) % 5 == 1 && held > 1_000m)
                {
                    var withdrawal = Round(held * 0.3m);
                    await Save(m.Voluntary, "Withdrawal", monthDays[k].AddDays(-2), withdrawal);
                    held -= withdrawal;
                }
            }
        }

        // The SACCO's share register taken on with the savings: 32,000 shares of 100 birr (the 3,200,000 of share capital brought over against 3900).
        // Two members buy more shares at the counter in Tikimt.
        if (sacco)
        {
            var held = Enumerable.Range(0, p.Members).Select(i => 500 + (i * 137) % 500).ToArray();
            held[0] += 32_000 - held.Sum();
            for (var i = 0; i < p.Members; i++)
            {
                await api.Post("/api/microfinance/take-on/shares", new { memberId = members[i].Id, date = D(takeOn), shares = held[i], reference = "Old share register" });
            }

            foreach (var i in new[] { 2, 9 })
            {
                await api.Post("/api/microfinance/share-transactions", new
                {
                    memberId = members[i].Id, kind = "Purchase", date = "2026-10-28", shares = 50, cashAccountCode = bank, reference = $"SR-{++counter:D5}",
                });
            }
        }
        else
        {
            // Two traders put money on fixed deposit for a year; one needed it back for her shop after four months and moved it to her voluntary savings.
            foreach (var (i, amount) in new[] { (6, 25_000m), (10, 40_000m) })
            {
                var account = (await api.Post("/api/microfinance/savings-accounts", new { memberId = members[i].Id, productId = fixedProduct, openedOn = "2026-08-03" })).Id();
                await Save(account, "Deposit", new DateOnly(2026, 8, 3), amount, $"FD-{i:D3}");
                if (i == 10)
                {
                    await api.Post($"/api/microfinance/savings-accounts/{account}/pay-out", new { date = "2026-12-02", toAccountId = members[i].Voluntary, reference = "Broken early: shop stock" });
                }
            }
        }

        // A teller's slip typed wrong, cancelled, and entered again under a new number.
        var wrong = await Save(members[1].Voluntary, "Deposit", new DateOnly(2026, 11, 20), 15_000m, "DS-TYPO");
        await api.Post($"/api/microfinance/savings-transactions/{wrong.Id()}/cancel");
        await Save(members[1].Voluntary, "Deposit", new DateOnly(2026, 11, 20), 1_500m, "DS-TYPO", wrong.Id());

        // Loans: about two in three members borrow, a few times their compulsory savings, with the next member as guarantor; paid out in the month they apply.
        var paidOut = new[] { new DateOnly(2026, 7, 22), new DateOnly(2026, 8, 19), new DateOnly(2026, 9, 23), new DateOnly(2026, 10, 21), new DateOnly(2026, 11, 18) };
        var loans = 0;
        var late = new List<(Guid Loan, decimal Outstanding, int Days)>();
        var rescheduled = false;
        var minutes = 0;
        var borrowers = Enumerable.Range(0, p.Members).Where(i => i % 3 != 2).ToList();
        foreach (var i in borrowers)
        {
            var m = members[i];
            var waiting = i == borrowers[^1] || i == borrowers[^2]; // the newest applications: one before the credit committee, one approved
            var on = waiting ? today.AddDays(-2) : paidOut[(i * 3 + i / 10) % paidOut.Length];
            if (on > today)
            {
                continue;
            }

            // The small-business loan starts at 20,000 and needs savings of a fifth of it; a client with less takes a group loan.
            var big = sacco ? i % 6 != 4 : i % 4 == 1 && compulsoryHeld[i] >= 4_000m;
            var product = loanProducts[big ? (sacco ? 0 : 1) : (sacco ? 1 : 0)];
            var share = sacco ? (big ? 0.25m : 0m) : (big ? 0.20m : 0.10m);
            var principal = big
                ? Math.Clamp(Math.Floor(compulsoryHeld[i] / share * 0.9m / 1_000m) * 1_000m, sacco ? 5_000m : 20_000m, sacco ? 500_000m : 300_000m)
                : sacco ? 5_000m + (i % 4) * 5_000m : Math.Clamp(Math.Floor(compulsoryHeld[i] / share * 0.9m / 500m) * 500m, 3_000m, 60_000m);

            var term = big ? (sacco ? 12 + (i % 3) * 6 : 12 + (i % 2) * 6) : (sacco ? 6 : 6 + (i % 2) * 6);
            var guarantor = members[(i + 1) % p.Members].Id;
            var weekly = !sacco && !big && i % 5 == 1; // market traders repay their group loan each market week
            object Application(decimal amount, Guid? amends = null) => new
            {
                memberId = m.Id, productId = product, appliedOn = D(on.AddDays(-7)), principal = amount, termMonths = term, annualRate = (decimal?)null,
                purpose = sacco ? (big ? "House improvement" : "School fees for the children") : (big ? "Stock for the shop" : "Petty trade at the market"),
                loanOfficerId = officers[m.Branch], guarantors = new[] { new { memberId = guarantor, amount = (decimal?)null } }.Take(big || !sacco ? 1 : 0).ToArray(),
                amendedFromId = amends, frequency = weekly ? "Weekly" : null,
            };

            // The appraisal: a teacher's salary, or a trader's sales, against the instalment (about a third of the income goes to it), and rent for some; for a
            // few the income is tighter and the loan is cut to what they can repay. Then the decision, with the committee's minute for the large ones.
            var rate = big ? (sacco ? 0.12m : 0.18m) : (sacco ? 0.10m : 0.20m);
            var obligations = i % 4 == 0 ? 1_500m : 0m;
            async Task<decimal> Appraise(Guid id, decimal amount)
            {
                var instalment = amount * (1m + rate * term / 12m) / term;
                var tight = big && sacco && i % 7 == 3 && amount >= 15_000m;
                var income = Math.Ceiling((instalment / (tight ? 0.5m : 0.30m) + obligations) / 500m) * 500m;
                income = tight ? income : Math.Max(income, sacco ? 9_000m + (i % 5) * 1_750m : 6_000m);
                var appraised = await api.Post($"/api/microfinance/loans/{id}/appraise", new
                {
                    monthlyIncome = income, otherObligations = obligations, on = D(on.AddDays(-5)),
                    notes = sacco ? "Salary letter from the school; rent paid to the kebele house" : "Visit to the business: a week's sales book seen",
                });
                return appraised.GetProperty("appraisal").GetProperty("recommendedAmount").GetDecimal();
            }

            async Task Approve(Guid id, decimal amount) => await api.Post($"/api/microfinance/loans/{id}/approve", new
            {
                on = D(on.AddDays(-3)), committeeReference = amount >= (sacco ? 100_000m : 50_000m) ? $"Credit committee minute {++minutes:D2}/2019" : null,
            });

            Guid? rejected = null;
            if (i == borrowers[^3])
            {
                // Asked for twice what the savings cover: turned down, and applied for again for what they do.
                var tooMuch = (await api.Post("/api/microfinance/loans", Application(Math.Min(principal * 2, big ? (sacco ? 500_000m : 300_000m) : (sacco ? 20_000m : 60_000m))))).Id();
                await api.Post($"/api/microfinance/loans/{tooMuch}/reject", new
                {
                    reason = "Asked for more than the compulsory savings cover; apply again for less", on = D(on.AddDays(-6)),
                });
                rejected = tooMuch;
            }

            var loan = (await api.Post("/api/microfinance/loans", Application(principal, rejected))).Id();
            if (i == 4)
            {
                // Approved for the wrong amount: cancelled before it was paid out, and applied for again under a new number.
                await Approve(loan, await Appraise(loan, principal));
                await api.Post($"/api/microfinance/loans/{loan}/cancel");
                principal = Round(principal * 0.8m, 1_000m);
                loan = (await api.Post("/api/microfinance/loans", Application(principal, loan))).Id();
            }

            var recommended = await Appraise(loan, principal);
            if (i == borrowers[^1])
            {
                continue; // appraised, waiting for the credit committee
            }

            await Approve(loan, recommended);
            if (i == borrowers[^2])
            {
                continue; // approved, to sign the agreement and be paid out on the member's next visit
            }

            await api.Post($"/api/microfinance/loans/{loan}/agreement", new { signedOn = D(on.AddDays(-1)), reference = $"AGR-{loans + 1:D4}" });

            var dto = await api.Post($"/api/microfinance/loans/{loan}/disburse", new { on = D(on), fromAccountCode = bank, firstRepaymentOn = (string?)null });
            loans++;

            // How the member repays: most on the due date; some stopped after the first instalment, some miss the latest two, one repays early in full.
            var habit = i % 10;
            var paid = 0;
            foreach (var x in dto.GetProperty("schedule").EnumerateArray())
            {
                var due = DateOnly.Parse(x.Str("dueOn"), CultureInfo.InvariantCulture);
                if (due > today || (habit == 3 && paid >= 1) || (habit == 7 && due > today.AddMonths(-2)))
                {
                    break;
                }

                var amount = x.GetProperty("total").GetDecimal();
                var paidOn = habit == 5 && due.AddDays(12) <= today ? due.AddDays(12) : due; // a member who pays twelve days after the due date
                if (paidOn > due && !sacco && !big)
                {
                    amount += Math.Ceiling(amount * Penalty * (paidOn.DayNumber - due.DayNumber - Grace) / 365m * 100m) / 100m; // and the group loan's penalty
                }

                await api.Post($"/api/microfinance/loans/{loan}/repayments", new { on = D(paidOn), amount, cashAccountCode = bank, reference = $"LR-{++counter:D5}" });
                paid++;
                if (habit == 0 && paid == 2)
                {
                    // Repaid in full today: the principal left and the interest of the month running; later interest is waived.
                    var payoff = (await api.Get($"/api/microfinance/loans/{loan}")).GetProperty("payoffToday").GetDecimal();
                    await api.Post($"/api/microfinance/loans/{loan}/repayments", new { on = D(today), amount = payoff, cashAccountCode = bank, reference = $"LR-{++counter:D5}" });
                    break;
                }
            }

            if (habit == 7 && !sacco && !rescheduled)
            {
                // Two instalments missed after the flood at the market: the credit committee spreads what is owed over six more months.
                rescheduled = true;
                await api.Post($"/api/microfinance/loans/{loan}/reschedule", new
                {
                    on = D(today), termMonths = 6, capitaliseInterest = true, reason = "Flood at the market: credit committee minute 11/2019",
                });
                continue;
            }

            if (habit == 3)
            {
                var now = await api.Get($"/api/microfinance/loans/{loan}");
                late.Add((loan, now.GetProperty("outstanding").GetDecimal(), now.GetProperty("daysInArrears").GetInt32()));
            }
        }

        // Collections follow-up on the loans behind, longest first: a call not answered and a visit due today; a promise to pay made at a visit and broken;
        // the guarantor asked to help, with a promise still to come; and the newest left for the loan officer to pick up.
        var behind = late.Where(l => l.Days > 0).OrderByDescending(l => l.Days).ToList();
        for (var k = 0; k < behind.Count; k++)
        {
            var (loan, _, _) = behind[k];
            switch (k % 4)
            {
                case 0:
                    await api.Post($"/api/microfinance/loans/{loan}/follow-ups", new
                    {
                        date = D(today.AddDays(-1)), kind = "Call", outcome = "NotReached", contact = "The member's phone", notes = "No answer twice; to visit at home",
                        nextActionOn = D(today),
                    });
                    break;
                case 1:
                    await api.Post($"/api/microfinance/loans/{loan}/follow-ups", new
                    {
                        date = D(today.AddDays(-14)), kind = "Visit", outcome = "PromisedToPay", contact = sacco ? "At the school staff room" : "At the market stall",
                        promisedAmount = 1_000m, promisedOn = D(today.AddDays(-4)), notes = sacco ? "Waiting for the salary arrears from the woreda" : "Sales slow during the fast",
                        nextActionOn = D(today.AddDays(-3)),
                    });
                    break;
                case 2:
                    await api.Post($"/api/microfinance/loans/{loan}/follow-ups", new
                    {
                        date = D(today.AddDays(-2)), kind = sacco ? "Employer" : "Guarantor", outcome = "PromisedToPay",
                        contact = sacco ? "The school's payroll office" : "The guarantor", promisedAmount = 1_500m, promisedOn = D(today.AddDays(5)),
                        notes = sacco ? "The instalment to be deducted from this month's salary" : "The guarantor will bring the member to the group meeting",
                    });
                    break;
            }
        }

        // Interest on savings for the first quarter, Hamle 1 to Meskerem 30, 2019 E.C., less 5% withholding tax.
        foreach (var product in new[] { compulsoryProduct, voluntaryProduct })
        {
            await api.Post("/api/microfinance/interest-runs", new { productId = product, from = D(takeOn), to = "2026-10-10" });
        }

        // The provision brought to what the classes require; at the MFI the board writes off the loan longest in arrears.
        var provision = await api.Post("/api/microfinance/provisions", new { companyId = company, on = D(today) });
        var writtenOff = "";
        if (!sacco && late.OrderByDescending(l => l.Days).FirstOrDefault() is { Days: > 90 } worst)
        {
            await api.Post($"/api/microfinance/loans/{worst.Loan}/write-off", new { on = D(today), reference = "Board minute 07/2019, item 3" });
            writtenOff = $", one written off ({worst.Outstanding.ToString("N2", CultureInfo.InvariantCulture)})";
            await api.Post($"/api/microfinance/loans/{worst.Loan}/recoveries", new { on = D(today), amount = Round(worst.Outstanding * 0.15m), cashAccountCode = bank, reference = "Paid by the guarantor" });
            provision = await api.Post("/api/microfinance/provisions", new { companyId = company, on = D(today) }); // the write-off used more than was provided for it
        }

        // This morning's text-message reminders (kept as not sent where no gateway is set up).
        await api.Post("/api/microfinance/reminders/send", new { companyId = company });

        return $"{p.Members} {p.Member}s with {2 * p.Members} savings accounts and {loans} loans paid out{writtenOff}, provision "
            + $"{provision.GetProperty("required").GetDecimal().ToString("N2", CultureInfo.InvariantCulture)}";
    }

    /// <summary>The MFI's loan officers ride motorcycles from branch to the villages; the supervision car goes to the branches.</summary>
    private static async Task<string> MotorcyclesAsync(Api api, Guid company, List<(Guid Id, string Name)> staff, DateOnly today)
    {
        string D(int days) => today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var riders = new[] { (5, "OR-1-2231", 300), (6, "OR-1-2277", 41), (7, "SD-1-0912", 510), (8, "OR-1-3150", 190) };
        var plates = new[] { "01-A14422 OR", "01-A14423 OR", "01-A14424 OR", "01-A14425 OR" };
        var vehicles = new List<(Guid Vehicle, Guid Driver)>();
        for (var i = 0; i < riders.Length; i++)
        {
            var (who, licence, expires) = riders[i];
            var driver = (await api.Post("/api/fleet/drivers", new
            {
                companyId = company, driver = new { employeeId = staff[who].Id, name = staff[who].Name, phone = $"+251 91{i + 1} 30{who}4{i}7", licenceNumber = licence, licenceGrade = "Motorcycle", licenceExpiresOn = D(expires) },
            })).Id();
            var vehicle = (await api.Post("/api/fleet/vehicles", new
            {
                companyId = company, odometerKm = 18_400 + i * 2_350,
                vehicle = new
                {
                    plateNumber = plates[i], make = "TVS", model = "HLX 125", year = 2023, kind = "Motorcycle", fuelType = "Benzine", tankCapacityLitres = 10m,
                    libreNumber = $"LB-2023-{7700 + i * 13}", department = "Branches", assetNumber = "KMF-M-001", defaultDriverId = driver, monthlyFuelLitres = 60m,
                },
            })).Id();
            vehicles.Add((vehicle, driver));
            await api.Post($"/api/fleet/vehicles/{vehicle}/documents", new
            {
                kind = "ThirdPartyInsurance", reference = $"TP-{today.Year}-{5410 + i}", issuer = "Oromia Insurance", issuedOn = D(-200 + i * 40), expiresOn = D(165 + i * 40 - (i == 1 ? 160 : 0)), cost = 950m,
            });
            for (var f = 0; f < 3; f++)
            {
                var fill = await api.Post("/api/fleet/fuel", new
                {
                    companyId = company, vehicleId = vehicle, driverId = driver, date = D(-24 + f * 9 + i), litres = 9m, amount = Math.Round(9m * 121.4m, 2), time = $"{8 + f}:{10 + i * 7:00}",
                    odometerKm = 18_400 + i * 2_350 + 300 + f * 290, fullTank = true, station = "NOC Adama road", receiptNumber = $"R-{4_100 + i * 10 + f}", payment = "Cash",
                });
                await api.Post($"/api/fleet/fuel/{fill.Id()}/submit");
            }
        }

        return ", and four loan officers' motorcycles with their insurance and fuel (one policy renews in five days)";
    }
}
