using System.Globalization;
using System.Text.Json;

namespace Gebeta.Demo;

/// <summary>
/// The Documentation Office of the demo company (docs/demo-data.md): five departments with managers, letters that came in over the last weeks in every
/// stage, some overdue, and letters and memos the company wrote, one of them signed and stamped in Gebeta with its final PDF. Dates follow the day of
/// loading. The people are users without an account in Keycloak: they can be chosen and have letters, but nobody can sign in as them.
/// </summary>
internal sealed class DemoLetters
{
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    private static readonly (string Username, string Name, string[] Roles)[] People =
    [
        ("demo.hana", "Hana Girma", ["Documentation Head", "Employee"]), ("demo.yonas", "Yonas Alemu", ["Letter Signatory", "Employee"]), ("demo.almaz", "Almaz Tesfaye", ["Employee"]),
        ("demo.bekele", "Bekele Worku", ["Employee"]), ("demo.sara", "Sara Mohammed", ["Employee"]), ("demo.dawit", "Dawit Lemma", ["Employee"]),
    ];

    private static readonly (string Code, string Name, string Amharic, string Manager, string? Deputy)[] Departments =
    [
        ("GM", "General Manager's Office", "የዋና ሥራ አስኪያጅ ጽሕፈት ቤት", "demo.yonas", null), ("FIN", "Finance", "ፋይናንስ", "demo.almaz", "demo.yonas"),
        ("HR", "Human Resources", "የሰው ኃይል አስተዳደር", "demo.sara", null), ("PROC", "Procurement", "ግዥ", "demo.bekele", null), ("PROD", "Production", "ምርት", "demo.dawit", null),
    ];

    private readonly Api api;
    private readonly Guid company;
    private readonly DemoClock? clock;
    private readonly DateOnly today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Addis).DateTime);
    private readonly Dictionary<string, Guid> users = [];
    private readonly Dictionary<string, Guid> departments = [];
    private readonly Dictionary<Guid, string?> due = [];

    private DemoLetters(Api api, Guid company, DemoClock? clock) => (this.api, this.company, this.clock) = (api, company, clock);

    /// <summary>Adds the letters to a demo company that is already there.</summary>
    public static async Task<string> AddAsync(Api api, TextWriter log, DemoClock? clock)
    {
        var demo = (await api.Get("/api/core/companies")).EnumerateArray().FirstOrDefault(c => c.Str("abbreviation") == DemoScript.Abbreviation);
        return demo.ValueKind == JsonValueKind.Undefined
            ? throw new InvalidOperationException($"The demo company ({DemoScript.Abbreviation}) is not in this database; load it first, without --letters.")
            : await LoadAsync(api, log, demo.Id(), clock);
    }

    public static async Task<string> LoadAsync(Api api, TextWriter log, Guid company, DemoClock? clock)
    {
        if ((await api.Get($"/api/letters/incoming?companyId={company}")).GetProperty("total").GetInt32() > 0)
        {
            throw new InvalidOperationException("The demo company already has letters; nothing was changed.");
        }

        var office = new DemoLetters(api, company, clock);
        log.WriteLine("• Documentation Office: departments, letters in and out in every stage, a stamp and a signed letter");
        try
        {
            await office.SetUpAsync();
            await office.IncomingAsync();
            await office.OutgoingAsync();
        }
        finally
        {
            api.As(null);
            clock?.Now();
        }

        return "Loaded the Documentation Office: 5 departments, 12 letters that came in (3 overdue, 1 confidential) and 7 letters and memos written, one with its final PDF.";
    }

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>From now on this person acts, so many days ago; without a clock, now.</summary>
    private void By(string username, int daysAgo, int hour = 10)
    {
        api.As(username, People.First(p => p.Username == username).Name);
        if (clock is null)
        {
            return;
        }

        var at = new DateTimeOffset(today.AddDays(-daysAgo).ToDateTime(new TimeOnly(hour, 15)), Addis);
        clock.Set(at < DateTimeOffset.UtcNow ? at : DateTimeOffset.UtcNow); // nothing in the future when it is loaded in the morning
    }

    private async Task SetUpAsync()
    {
        var roles = (await api.Get("/api/core/roles")).EnumerateArray().ToDictionary(r => r.Str("name"), r => r.Id());
        foreach (var (username, name, held) in People)
        {
            api.As(username, name);
            users[username] = (await api.Get("/api/me")).Id(); // the first request of a new person makes their user
            api.As(null);
            foreach (var role in held)
            {
                await api.Put($"/api/core/users/{users[username]}/roles/{roles[role]}", new { });
            }

            await api.Put($"/api/core/users/{users[username]}/companies/{company}", new { });
        }

        var there = (await api.Get($"/api/core/departments?companyId={company}")).EnumerateArray().ToDictionary(d => d.Str("code"), d => d.Id());
        foreach (var (code, name, nameAmharic, manager, deputy) in Departments)
        {
            departments[code] = there.TryGetValue(code, out var id) ? id : (await api.Post("/api/core/departments",
                new { companyId = company, code, name, nameAmharic, managerId = users[manager], deputyId = deputy is null ? (Guid?)null : users[deputy] })).Id();
        }
    }

    private object Department(string code) => new { departmentId = departments[code] };

    /// <summary>Registers a letter so many days ago; a reply-by date counts from today, negative when it has passed.</summary>
    private async Task<Guid> Came(int daysAgo, string sender, string? reference, string subject, string channel = "Hand", string urgency = "Normal", int? replyIn = null, int enclosures = 0,
        bool confidential = false, string? notes = null)
    {
        By("demo.hana", daysAgo, 9);
        var on = today.AddDays(-daysAgo);
        var by = replyIn is { } days ? D(today.AddDays(days)) : null;
        var id = (await api.Post("/api/letters/incoming", new
        {
            companyId = company,
            letter = new { senderName = sender, senderReference = reference, letterDate = D(on.AddDays(-2)), subject, receivedOn = D(on), channel, urgency, confidential,
                replyBy = by, enclosures, notes },
        })).Id();
        due[id] = by;
        return id;
    }

    private Task<JsonElement> Dispatch(Guid letter, string to, string? note = null, params string[] copies) =>
        api.Post($"/api/letters/incoming/{letter}/dispatch", new { to = Department(to), copies = copies.Select(Department), replyBy = due[letter], note });

    private async Task Step(Guid letter, string by, int daysAgo, string step, string? note = null, int hour = 14)
    {
        By(by, daysAgo, hour);
        await api.Post($"/api/letters/incoming/{letter}/{step}", new { note });
    }

    private Guid audit;

    private async Task IncomingAsync()
    {
        audit = await Came(24, "የገቢዎች ሚኒስቴር", "MOR/LTO/4471/19", "የ2018 ዓ.ም. የሒሳብ መግለጫ እና የኦዲት ሪፖርት እንዲላክ ስለመጠየቅ", "Hand", "Urgent", replyIn: -6, enclosures: 1);
        await Dispatch(audit, "FIN", "ሪፖርቱ ተዘጋጅቶ ይቅረብ", "GM");
        await Step(audit, "demo.almaz", 23, "accept");
        await Step(audit, "demo.almaz", 8, "close", "Answered with the audited statements");

        var wheat = await Came(21, "Oromia Farmers' Cooperative Union", "OFCU/0912", "New price for wheat from Tahsas", "Email", replyIn: -5, enclosures: 2);
        await Dispatch(wheat, "PROC", "Compare with the blanket agreement", "FIN");
        await Step(wheat, "demo.bekele", 20, "accept");

        var audience = await Came(18, "የአዳማ ከተማ አስተዳደር", "አዳ/ከተ/3318", "የፋብሪካው ፍሳሽ ቆሻሻ አያያዝ ስለመፈተሽ", "Hand", "VeryUrgent", replyIn: -2);
        await Dispatch(audience, "PROD");

        var insurance = await Came(16, "Nyala Insurance", "NI/MTR/20771", "Renewal of the motor insurance policies", "Courier", replyIn: -1, enclosures: 3);
        await Dispatch(insurance, "FIN");
        await Step(insurance, "demo.almaz", 15, "accept");
        if (clock is not null)
        {
            await Step(insurance, "demo.hana", 0, "remind", hour: 8);
        }

        var pension = await Came(14, "የግል ድርጅት ሠራተኞች ማኅበራዊ ዋስትና አስተዳደር", "POESSA/8834", "የጡረታ መዋጮ ክፍያ ማስታረቅ", "Post", replyIn: 6);
        await Dispatch(pension, "HR", copies: "FIN");
        await Step(pension, "demo.sara", 13, "accept");

        var student = await Came(11, "Adama Science and Technology University", "ASTU/IL/556", "Internship places for five food engineering students", "Email", replyIn: 9, enclosures: 1);
        await Dispatch(student, "HR");
        await Step(student, "demo.sara", 10, "accept");
        await Step(student, "demo.sara", 9, "close", "Two places from Yekatit; the university was told by telephone");

        var court = await Came(9, "የአዳማ ልዩ ዞን ከፍተኛ ፍርድ ቤት", "መ/ቁ 218845", "መጥሪያ፡ የሥራ ክርክር ጉዳይ", "Hand", "VeryUrgent", replyIn: 4, enclosures: 4, confidential: true);
        await Dispatch(court, "GM", "ለሕግ አማካሪ ይተላለፍ");

        var power = await Came(7, "Ethiopian Electric Utility", "EEU/AD/7102", "Planned power interruption on the industrial feeder", "Fax", "Urgent");
        await Dispatch(power, "PROD", copies: "GM");
        await Step(power, "demo.dawit", 7, "accept");
        await Step(power, "demo.dawit", 6, "close", "The second shift was moved to Sunday");

        var offer = await Came(5, "Sunshine Packaging PLC", null, "Offer for printed pasta cartons", "Hand", enclosures: 2);
        await Dispatch(offer, "PROD");
        await Step(offer, "demo.dawit", 4, "return", "This is for Procurement");
        By("demo.hana", 4, 16);
        await Dispatch(offer, "PROC");

        var thanks = await Came(3, "ሠላም የሕፃናት መንደር", null, "ለተደረገው የዱቄት ድጋፍ ምስጋና", "Hand");
        await Step(thanks, "demo.hana", 3, "close", "ለመረጃ ተቀምጧል", 11);

        await Came(1, "Ministry of Trade and Regional Integration", "MoTRI/QA/1190", "Inspection of fortified flour labels", "Hand", "Urgent", replyIn: 12, enclosures: 1);
        var mistake = await Came(0, "የአዳማ ከተማ አስተዳደር", null, "በስህተት የመጣ ደብዳቤ", "Hand");
        await Step(mistake, "demo.hana", 0, "cancel", "Addressed to another company and handed back", 11);
    }

    private async Task<Guid> Write(string by, int daysAgo, string kind, string language, string from, string? toName, string? toAddress, string[] to, string subject, string body, string[]? reviewers = null,
        string[]? copies = null, string? outsideCopies = null, Guid? answers = null, int enclosures = 0, bool submit = true)
    {
        By(by, daysAgo);
        var letter = (await api.Post("/api/letters/outgoing", new
        {
            companyId = company,
            letter = new
            {
                kind, language, fromDepartmentId = departments[from], toName, toAddress, to = to.Select(Department), copies = (copies ?? []).Select(Department), outsideCopies, subject, body, urgency = "Normal",
                confidential = false, enclosures, inReplyToId = answers, reviewerIds = (reviewers ?? []).Select(r => users[r]), signerId = users["demo.yonas"],
                signerTitle = language == "Amharic" ? "ዋና ሥራ አስኪያጅ" : "General Manager",
            },
        })).Id();
        if (submit)
        {
            await api.Post($"/api/letters/outgoing/{letter}/submit", new { });
        }

        return letter;
    }

    private async Task Do(Guid letter, string by, int daysAgo, string step, object? body = null, int hour = 14)
    {
        By(by, daysAgo, hour);
        await api.Post($"/api/letters/outgoing/{letter}/{step}", body ?? new { });
    }

    private async Task OutgoingAsync()
    {
        By("demo.hana", 12);
        var stamp = (await api.Upload("/api/letters/stamps", "stamp.png", new() { ["companyId"] = company.ToString(), ["name"] = "Round stamp (sample)" })).Id();
        By("demo.yonas", 12);
        await api.Upload("/api/letters/signature", "signature.png", []);

        // Signed and stamped in Gebeta.
        var answer = await Write("demo.almaz", 10, "Letter", "Amharic", "FIN", "የገቢዎች ሚኒስቴር", "አዲስ አበባ", [], "የ2018 ዓ.ም. የሒሳብ መግለጫ እና የኦዲት ሪፖርት ስለመላክ",
            "በቁጥር MOR/LTO/4471/19 በተጻፈ ደብዳቤ የ2018 ዓ.ም. የሒሳብ መግለጫዎቻችን በኦዲተር ተረጋግጠው እንዲላኩ መጠየቃችሁ ይታወሳል።\n\nበዚሁ መሠረት የተጠየቁትን መግለጫዎች ከዚህ ደብዳቤ ጋር አያይዘን የላክን መሆኑን እንገልጻለን።\n\nከሠላምታ ጋር",
            ["demo.bekele"], ["GM"], "የኦዲት አገልግሎት ኮርፖሬሽን", audit, enclosures: 2);
        await Do(answer, "demo.bekele", 10, "approve", new { note = "ቁጥሮቹን አመሳክሬያለሁ" }, 15);
        await Do(answer, "demo.yonas", 9, "sign");
        await Do(answer, "demo.hana", 9, "number", hour: 15);
        await Do(answer, "demo.hana", 9, "finalise", new { stampId = stamp }, 16);
        await Do(answer, "demo.hana", 8, "dispatch", new { channel = "Hand" }, 9);
        await Do(answer, "demo.hana", 8, "deliver", new { note = "ወ/ሮ ሐና ተሾመ", on = clock is null ? D(today) : D(today.AddDays(-8)) }, 16);

        // Signed and stamped on paper; not known yet whether it arrived.
        var bank = await Write("demo.almaz", 6, "Letter", "English", "FIN", "Commercial Bank of Ethiopia, Adama Branch", "Adama", [], "Letter of guarantee for the wheat purchase",
            "We ask you to issue a letter of guarantee in favour of the Oromia Farmers' Cooperative Union for the wheat we buy this quarter.\n\nPlease charge your commission to our account with you.\n\nYours sincerely,");
        await Do(bank, "demo.yonas", 6, "approve");
        await Do(bank, "demo.hana", 5, "number");
        await Do(bank, "demo.hana", 5, "dispatch", new { channel = "Courier", onPaper = true }, 15);

        // A memo to every department.
        var memo = await Write("demo.sara", 5, "Memo", "Amharic", "HR", null, null, ["FIN", "PROC", "PROD"], "የዓመት ፈቃድ ዕቅድ ስለማቅረብ", "የሥራ ክፍሎች የሠራተኞቻቸውን የዓመት ፈቃድ ዕቅድ እስከ ወሩ መጨረሻ ድረስ ለሰው ኃይል አስተዳደር እንዲያቀርቡ እናሳስባለን።");
        await Do(memo, "demo.yonas", 5, "approve", hour: 15);
        await Do(memo, "demo.hana", 4, "number");
        await Do(memo, "demo.hana", 4, "dispatch", new { }, 15);

        var numbered = await Write("demo.bekele", 3, "Letter", "English", "PROC", "Sunshine Packaging PLC", "Addis Ababa", [], "Samples of printed cartons", "Please send us five samples of each carton in your offer before we compare prices.\n\nYours sincerely,");
        await Do(numbered, "demo.yonas", 2, "sign");
        await Do(numbered, "demo.hana", 1, "number");

        var approved = await Write("demo.dawit", 2, "Letter", "Amharic", "PROD", "የአዳማ ከተማ አስተዳደር", "አዳማ", [], "የፍሳሽ ማጣሪያ ዕቅድ ስለማሳወቅ", "የፍሳሽ ማጣሪያው ጥገና በሚቀጥለው ወር እንደሚጠናቀቅ እናሳውቃለን።\n\nከሠላምታ ጋር");
        await Do(approved, "demo.yonas", 1, "approve");

        await Write("demo.sara", 1, "Letter", "English", "HR", "Adama Science and Technology University", "Adama", [], "Internship places from Yekatit", "We can take two students from Yekatit.\n\nYours sincerely,", ["demo.almaz"]);
        await Write("demo.almaz", 0, "Letter", "English", "FIN", "Nyala Insurance", "Addis Ababa", [], "Motor insurance renewal", "We are checking the list of vehicles and will confirm the renewal this week.", submit: false);
    }
}
