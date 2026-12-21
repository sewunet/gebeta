using System.Net;
using System.Net.Http.Json;
using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Documents.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The Documentation Office (docs/modules/documents.md): departments, the register of incoming letters, dispatch, and who may open what.</summary>
public class LettersApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static readonly string[] Staff = [DocumentsPermissions.LettersWork, "core.attachments.read"];
    private static readonly string[] Clerk = [.. Staff, DocumentsPermissions.IncomingRead, DocumentsPermissions.IncomingCreate, DocumentsPermissions.IncomingEdit, DocumentsPermissions.IncomingCancel, "core.attachments.create", "core.attachments.delete", "core.history.read"];

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<(HttpClient Client, Guid Id)> UserAsync(HttpClient admin, Guid companyId, string username, string[] permissions)
    {
        var client = factory.ClientFor(username);
        var me = (await client.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!;
        var role = await Read<RoleDto>(await admin.PostAsJsonAsync(U("/api/core/roles"), new { name = $"Role of {username}", permissions }, Ct));
        (await admin.PutAsync(U($"/api/core/users/{me.Id}/roles/{role.Id}"), null, Ct)).EnsureSuccessStatusCode();
        (await admin.PutAsync(U($"/api/core/users/{me.Id}/companies/{companyId}"), null, Ct)).EnsureSuccessStatusCode();
        return (client, me.Id);
    }

    private static object Letter(string subject, bool confidential = false, string? replyBy = null, string receivedOn = "2026-01-05") =>
        new { senderName = "Ministry of Revenues", senderReference = "MOR/77", letterDate = "2026-01-02", subject, receivedOn, channel = "Hand", urgency = "Urgent", confidential, replyBy, enclosures = 1 };

    private static async Task<IncomingLetterDto> RegisterAsync(HttpClient office, Guid companyId, object letter) =>
        await Read<IncomingLetterDto>(await office.PostAsJsonAsync(U("/api/letters/incoming"), new { companyId, letter }, Ct));

    [Fact]
    public async Task A_letter_is_numbered_dispatched_to_a_department_accepted_by_its_manager_and_closed()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Letters PLC", Ct);
        var (office, _) = await UserAsync(admin, company.Id, "letters.office", Clerk);
        var (manager, managerId) = await UserAsync(admin, company.Id, "letters.manager", Staff);
        var (colleague, colleagueId) = await UserAsync(admin, company.Id, "letters.colleague", Staff);
        var (_, outsiderId) = await UserAsync(admin, company.Id, "letters.outsider", ["core.companies.read"]);

        async Task<DepartmentDto> Department(string code, string name, Guid? managerOf) =>
            await Read<DepartmentDto>(await admin.PostAsJsonAsync(U("/api/core/departments"), new { companyId = company.Id, code, name, nameAmharic = "ፋይናንስ", managerId = managerOf }, Ct));
        var finance = await Department("fin", "Finance", managerId);
        var empty = await Department("LAW", "Legal", null);
        var locked = await Department("ICT", "ICT", outsiderId);
        Assert.Equal(("FIN", "Test letters.manager"), (finance.Code, finance.ManagerName));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/core/departments"), new { companyId = company.Id, code = "FIN", name = "Again" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/core/departments/{empty.Id}"), new { name = "Legal", managerId = Guid.NewGuid(), isActive = true }, Ct)).StatusCode);

        var first = await RegisterAsync(office, company.Id, Letter("Tax audit 100%", replyBy: "2026-01-20"));
        var second = await RegisterAsync(office, company.Id, Letter("Second letter"));
        Assert.Matches("^IN/0001/20[0-9]{2}$", first.Number);
        Assert.Matches("^IN/0002/20[0-9]{2}$", second.Number);
        Assert.True(first.IsOverdue);

        // Only those who can open a letter are offered, and a department without such a leader cannot receive one.
        var choices = (await office.GetFromJsonAsync<RecipientChoicesDto>(U($"/api/letters/recipients?companyId={company.Id}"), Ct))!;
        Assert.DoesNotContain(choices.People, p => p.Id == outsiderId);
        Assert.Equal([true, false, false], new[] { finance, empty, locked }.Select(d => choices.Departments.Single(c => c.Id == d.Id).CanReceive));
        Assert.Equal(HttpStatusCode.BadRequest, (await office.PostAsJsonAsync(U($"/api/letters/incoming/{first.Id}/dispatch"), new { to = new { departmentId = empty.Id } }, Ct)).StatusCode);

        // Before it is sent to them, staff neither see the register nor the letter.
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(U($"/api/letters/incoming?companyId={company.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync(U($"/api/letters/incoming/{first.Id}"), Ct)).StatusCode);

        var sent = await Read<IncomingLetterDto>(await office.PostAsJsonAsync(U($"/api/letters/incoming/{first.Id}/dispatch"),
            new { to = new { departmentId = finance.Id }, copies = new[] { new { userId = colleagueId } }, replyBy = "2026-01-25", note = "Please answer" }, Ct));
        Assert.Equal(("Dispatched", "Finance", new DateOnly(2026, 1, 25)), (sent.Status, sent.Holder!.DepartmentName, sent.ReplyBy));

        var waiting = Assert.Single((await manager.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/mine?companyId={company.Id}"), Ct))!.Items);
        Assert.Equal(first.Id, waiting.Id);
        var inbox = (await manager.GetFromJsonAsync<NotificationPageDto>(U("/api/notifications"), Ct))!;
        Assert.Contains(inbox.Items, n => n.LinkKind == "IncomingLetter" && n.LinkId == first.Id);

        // A copy may be read and never waits for anyone; only the manager may work on the letter.
        Assert.Empty((await colleague.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/mine?companyId={company.Id}"), Ct))!.Items);
        Assert.Single((await colleague.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/mine?companyId={company.Id}&all=true"), Ct))!.Items);
        Assert.False((await colleague.GetFromJsonAsync<IncomingLetterDto>(U($"/api/letters/incoming/{first.Id}"), Ct))!.Actions.Accept);
        Assert.Equal(HttpStatusCode.Conflict, (await colleague.PostAsJsonAsync(U($"/api/letters/incoming/{first.Id}/accept"), new { }, Ct)).StatusCode);

        async Task<IncomingLetterDto> Step(HttpClient who, string step, object body) => await Read<IncomingLetterDto>(await who.PostAsJsonAsync(U($"/api/letters/incoming/{first.Id}/{step}"), body, Ct));
        Assert.True((await Step(manager, "accept", new { })).Actions.Close);
        await Step(manager, "forward", new { to = new { userId = colleagueId }, note = "Yours" });
        Assert.Single((await colleague.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/mine?companyId={company.Id}"), Ct))!.Items);
        await Step(colleague, "accept", new { });
        Assert.Equal("Closed", (await Step(colleague, "close", new { note = "Answered" })).Status);
        Assert.Equal("Accepted", (await Step(office, "reopen", new { note = "They wrote again" })).Status);
        Assert.Equal("Registered", (await Step(colleague, "return", new { note = "For Legal" })).Status);

        // The register: open and overdue ones, and a search in which % is a character like any other.
        async Task<int> Found(string query) => (await office.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/incoming?companyId={company.Id}&{query}"), Ct))!.Total;
        Assert.Equal((2, 1, 1, 0), (await Found("show=open"), await Found("show=overdue"), await Found("search=100%25"), await Found("search=200%25")));
        Assert.Equal((1, 2), (await Found("search=in/0002"), await Found("search=mor/77")));
        (await office.PostAsJsonAsync(U($"/api/letters/incoming/{second.Id}/cancel"), new { note = "Registered twice" }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(1, await Found("show=cancelled"));
        Assert.Matches("^IN/0003/", (await RegisterAsync(office, company.Id, Letter("Third"))).Number);
    }

    [Fact]
    public async Task A_confidential_letter_its_scan_and_its_history_open_only_for_those_it_was_sent_to()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Secret Letters PLC", Ct);
        var other = await admin.NewCompanyAsync("Elsewhere Letters PLC", Ct);
        var (registrar, _) = await UserAsync(admin, company.Id, "secret.registrar", Clerk);
        var (clerk, _) = await UserAsync(admin, company.Id, "secret.clerk", Clerk);
        var (head, _) = await UserAsync(admin, company.Id, "secret.head", [.. Clerk, DocumentsPermissions.Confidential]);
        var (director, directorId) = await UserAsync(admin, company.Id, "secret.director", [.. Staff, "core.history.read", "core.attachments.create", "core.attachments.delete"]);
        var (stranger, _) = await UserAsync(admin, other.Id, "secret.stranger", [.. Clerk, DocumentsPermissions.Confidential]);
        var letter = await RegisterAsync(registrar, company.Id, Letter("Dismissal of the director", confidential: true));
        MultipartFormDataContent Scan() => new()
        {
            { new StringContent(company.Id.ToString()), "companyId" }, { new StringContent(letter.Id.ToString()), "entityId" },
            { new ByteArrayContent("%PDF-1.7 scan"u8.ToArray()), "file", "scan.pdf" },
        };
        var scan = await Read<AttachmentDto>(await registrar.PostAsync(U("/api/attachments"), Scan(), Ct));

        async Task Sees(HttpClient who, bool may)
        {
            var expected = may ? HttpStatusCode.OK : HttpStatusCode.NotFound;
            foreach (var path in new[] { $"/api/letters/incoming/{letter.Id}", $"/api/attachments?companyId={company.Id}&entityId={letter.Id}", $"/api/attachments/{scan.Id}/content", $"/api/history/{letter.Id}" })
            {
                Assert.Equal((path, expected), (path, (await who.GetAsync(U(path), Ct)).StatusCode));
            }
        }

        await Sees(registrar, true);
        await Sees(head, true);
        await Sees(clerk, false);
        await Sees(director, false);
        await Sees(stranger, false);
        Assert.Equal(HttpStatusCode.NotFound, (await clerk.PostAsync(U("/api/attachments"), Scan(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clerk.PostAsJsonAsync(U($"/api/letters/incoming/{letter.Id}/cancel"), new { note = "x" }, Ct)).StatusCode);

        // Another clerk sees that the number is taken, and nothing the letter says; searching its subject finds nothing.
        var row = Assert.Single((await clerk.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/incoming?companyId={company.Id}"), Ct))!.Items);
        Assert.Equal((letter.Number, true, null, null, null), (row.Number, row.Hidden, row.Subject, row.SenderName, row.SenderReference));
        Assert.Equal(0, (await clerk.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/incoming?companyId={company.Id}&search=dismissal"), Ct))!.Total);
        Assert.Equal(1, (await registrar.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/incoming?companyId={company.Id}&search=dismissal"), Ct))!.Total);

        (await registrar.PostAsJsonAsync(U($"/api/letters/incoming/{letter.Id}/dispatch"), new { to = new { userId = directorId } }, Ct)).EnsureSuccessStatusCode();
        await Sees(director, true);
        var notice = (await director.GetFromJsonAsync<NotificationPageDto>(U("/api/notifications"), Ct))!.Items.Single(n => n.LinkId == letter.Id);
        Assert.DoesNotContain("Dismissal", notice.Title + notice.Body);
        Assert.Equal(HttpStatusCode.NotFound, (await director.PostAsync(U("/api/attachments"), Scan(), Ct)).StatusCode); // scans are the office's
    }

    [Fact]
    public async Task A_letter_is_written_approved_numbered_and_dispatched_and_each_reader_sees_it_in_their_turn()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Outgoing Letters PLC", Ct);
        string[] office = [.. Clerk, DocumentsPermissions.OutgoingRead, DocumentsPermissions.OutgoingEdit];
        var (clerk, _) = await UserAsync(admin, company.Id, "out.office", office);
        var (head, _) = await UserAsync(admin, company.Id, "out.head", [.. office, DocumentsPermissions.Confidential]);
        var (writer, writerId) = await UserAsync(admin, company.Id, "out.writer", [.. Staff, "core.attachments.create", "core.attachments.delete"]);
        var (lawyer, lawyerId) = await UserAsync(admin, company.Id, "out.lawyer", [.. Staff, "core.history.read"]);
        var (signer, signerId) = await UserAsync(admin, company.Id, "out.signer", [.. Staff, DocumentsPermissions.OutgoingSign]);
        var (reader, readerId) = await UserAsync(admin, company.Id, "out.reader", Staff);
        Assert.Contains((await writer.GetFromJsonAsync<RecipientChoicesDto>(U($"/api/letters/recipients?companyId={company.Id}"), Ct))!.Signers, p => p.Id == signerId);

        object Draft(string kind = "Letter", bool confidential = false, Guid? signs = null, string subject = "Answer on the audit") => new
        {
            kind, language = "Amharic", toName = "Ministry of Revenues", to = new[] { new { userId = readerId } }, copies = new[] { new { userId = readerId } }, subject, body = "Dear Sir,", urgency = "Normal",
            confidential, enclosures = 1, reviewerIds = kind == "Letter" ? new[] { lawyerId } : [], signerId = signs ?? signerId, signerTitle = "General Manager",
        };
        Task<HttpResponseMessage> Write(HttpClient who, object letter, Guid? answers = null) => who.PostAsJsonAsync(U("/api/letters/outgoing"), new { companyId = company.Id, inReplyToId = answers, letter }, Ct);
        Task<HttpResponseMessage> Do(HttpClient who, Guid id, string step, object? body = null) => who.PostAsJsonAsync(U($"/api/letters/outgoing/{id}/{step}"), body ?? new { }, Ct);
        async Task<OutgoingLetterDto> Step(HttpClient who, Guid id, string step, object? body = null) => await Read<OutgoingLetterDto>(await Do(who, id, step, body));
        async Task<HttpStatusCode> Opens(HttpClient who, Guid id) => (await who.GetAsync(U($"/api/letters/outgoing/{id}"), Ct)).StatusCode;
        async Task<OutgoingLetterPageDto> Box(HttpClient who, string box) => (await who.GetFromJsonAsync<OutgoingLetterPageDto>(U($"/api/letters/outgoing/mine?companyId={company.Id}&box={box}"), Ct))!;
        async Task<OutgoingLetterPageDto> Register(HttpClient who, string query = "") => (await who.GetFromJsonAsync<OutgoingLetterPageDto>(U($"/api/letters/outgoing?companyId={company.Id}&{query}"), Ct))!;
        async Task<HttpStatusCode> Attach(HttpClient who, Guid id)
        {
            using var form = new MultipartFormDataContent { { new StringContent(company.Id.ToString()), "companyId" }, { new StringContent(id.ToString()), "entityId" }, { new ByteArrayContent("%PDF-1.7 x"u8.ToArray()), "file", "x.pdf" } };
            return (await who.PostAsync(U("/api/attachments"), form, Ct)).StatusCode;
        }

        // An answer is written only by someone who can open the letter it answers.
        var arrived = await RegisterAsync(clerk, company.Id, Letter("Tax audit"));
        Assert.Equal(HttpStatusCode.NotFound, (await Write(writer, Draft(), arrived.Id)).StatusCode);
        (await clerk.PostAsJsonAsync(U($"/api/letters/incoming/{arrived.Id}/dispatch"), new { to = new { userId = writerId } }, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Write(writer, Draft(signs: lawyerId), arrived.Id)).StatusCode); // may not sign
        var letter = await Read<OutgoingLetterDto>(await Write(writer, Draft(), arrived.Id));
        Assert.Equal((arrived.Number, "Draft", null), (letter.InReplyToNumber, letter.Status, letter.Number));

        // A draft is its writer's alone; the round goes lawyer, signer, office.
        foreach (var who in new[] { lawyer, signer, clerk, head, reader })
        {
            Assert.Equal(HttpStatusCode.NotFound, await Opens(who, letter.Id));
        }

        Assert.Contains(await Attach(writer, letter.Id), new[] { HttpStatusCode.OK, HttpStatusCode.Created });
        Assert.Equal("Test out.lawyer", (await Step(writer, letter.Id, "submit")).WaitingFor);
        Assert.Equal(HttpStatusCode.NotFound, await Attach(writer, letter.Id)); // what they approve stays as it is
        Assert.Equal(letter.Id, Assert.Single((await Box(lawyer, "Waiting")).Items).Id);
        Assert.Contains((await lawyer.GetFromJsonAsync<NotificationPageDto>(U("/api/notifications"), Ct))!.Items, n => n.LinkKind == "OutgoingLetter" && n.LinkId == letter.Id);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await Opens(signer, letter.Id), await Opens(clerk, letter.Id)));
        await Step(lawyer, letter.Id, "approve", new { note = "Good" });
        Assert.Equal("Draft", (await Step(signer, letter.Id, "send-back", new { note = "Name the year" })).Status);
        (await writer.PutAsJsonAsync(U($"/api/letters/outgoing/{letter.Id}"), Draft(subject: "Answer on the 2018 audit"), Ct)).EnsureSuccessStatusCode();
        await Step(writer, letter.Id, "submit");
        await Step(lawyer, letter.Id, "approve");
        Assert.Equal(0, (await Register(clerk)).Total);
        Assert.Equal("Approved", (await Step(signer, letter.Id, "approve")).Status);
        Assert.Equal(1, (await Register(clerk, "show=open")).Total);

        // Only the office numbers and dispatches. Two at once give one number.
        Assert.Equal(HttpStatusCode.Forbidden, (await Do(writer, letter.Id, "number")).StatusCode);
        var twice = await Task.WhenAll(Do(clerk, letter.Id, "number"), Do(head, letter.Id, "number"));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], twice.Select(r => r.StatusCode).Order());
        Assert.Matches("^OUT/0001/20[0-9]{2}$", (await Register(clerk)).Items.Single().Number);
        Assert.Equal(HttpStatusCode.NotFound, await Opens(reader, letter.Id));
        Assert.Equal(HttpStatusCode.BadRequest, (await Do(clerk, letter.Id, "dispatch")).StatusCode);
        Assert.Equal("Dispatched", (await Step(clerk, letter.Id, "dispatch", new { channel = "Courier", onPaper = true })).Status);
        Assert.Equal(1, (await Register(clerk, "show=undelivered")).Total);
        Assert.Equal("W/ro Hana", (await Step(clerk, letter.Id, "deliver", new { note = "W/ro Hana" })).ReceivedBy);
        Assert.Equal(letter.Id, Assert.Single((await Box(reader, "Received")).Items).Id);
        Assert.Equal(letter.Id, Assert.Single((await clerk.GetFromJsonAsync<List<OutgoingLetterRowDto>>(U($"/api/letters/incoming/{arrived.Id}/answers"), Ct))!).Id);
        Assert.Equal((1, 0, 1), ((await Register(clerk, "search=2018%20audit")).Total, (await Register(clerk, "kind=Memo")).Total, (await Register(clerk, "search=out/0001")).Total));

        // A memo has a series of its own. A confidential one is for the head of the office, not for every clerk.
        var memo = await Read<OutgoingLetterDto>(await Write(writer, Draft("Memo", confidential: true, subject: "Pay review")));
        await Step(writer, memo.Id, "submit");
        await Step(signer, memo.Id, "approve");
        Assert.Equal(HttpStatusCode.NotFound, (await Do(clerk, memo.Id, "number")).StatusCode);
        var row = (await Register(clerk, "kind=Memo")).Items.Single();
        Assert.Equal((true, null, null, 0), (row.Hidden, row.Subject, row.WrittenByName, row.To.Count));
        Assert.Equal((0, 1), ((await Register(clerk, "search=pay%20review")).Total, (await Register(head, "search=pay%20review")).Total));
        Assert.Matches("^MEMO/0001/20[0-9]{2}$", (await Step(head, memo.Id, "number")).Number);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), ((await lawyer.GetAsync(U($"/api/history/{memo.Id}"), Ct)).StatusCode, await Opens(lawyer, memo.Id)));
        await Step(head, memo.Id, "dispatch");
        Assert.Equal(HttpStatusCode.OK, await Opens(reader, memo.Id));
        Assert.DoesNotContain((await reader.GetFromJsonAsync<NotificationPageDto>(U("/api/notifications"), Ct))!.Items, n => (n.Title + n.Body).Contains("Pay review", StringComparison.Ordinal));

        // Nor may its attachments or the letter be reached from another company.
        var other = await admin.NewCompanyAsync("Other Outgoing PLC", Ct);
        var (stranger, _) = await UserAsync(admin, other.Id, "out.stranger", [.. office, DocumentsPermissions.Confidential]);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await Opens(stranger, letter.Id), (await stranger.GetAsync(U($"/api/letters/outgoing?companyId={company.Id}"), Ct)).StatusCode));
    }

    [Fact]
    public async Task A_letter_is_signed_with_a_fresh_password_stamped_into_a_final_pdf_and_checked_by_anyone_who_holds_it()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Sealed Letters PLC", Ct);
        var (head, _) = await UserAsync(admin, company.Id, "seal.head", [.. Clerk, DocumentsPermissions.OutgoingRead, DocumentsPermissions.OutgoingEdit, DocumentsPermissions.StampsCreate, DocumentsPermissions.StampsEdit, DocumentsPermissions.Confidential]);
        var (clerk, _) = await UserAsync(admin, company.Id, "seal.clerk", [.. Clerk, DocumentsPermissions.OutgoingRead, DocumentsPermissions.OutgoingEdit]);
        var (signer, signerId) = await UserAsync(admin, company.Id, "seal.signer", [.. Staff, DocumentsPermissions.OutgoingSign]);
        var (other, _) = await UserAsync(admin, company.Id, "seal.other", [.. Staff, DocumentsPermissions.OutgoingSign]);
        static void SignedIn(HttpClient who, int minutesAgo)
        {
            who.DefaultRequestHeaders.Remove(TestAuthHandler.SignedInHeader);
            who.DefaultRequestHeaders.Add(TestAuthHandler.SignedInHeader, minutesAgo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // The smallest PNG that counts as a picture here: 20 x 20, one colour.
        var picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABQAAAAUCAIAAAAC64paAAAAGklEQVR42mOQ1q8iGzGMah7VPKp5VPPAagYAV4syUAKNPP4AAAAASUVORK5CYII=");
        async Task<HttpResponseMessage> Upload(HttpClient who, string path, byte[] bytes, string name = "Round stamp")
        {
            using var form = new MultipartFormDataContent { { new StringContent(company.Id.ToString()), "companyId" }, { new StringContent(name), "name" }, { new ByteArrayContent(bytes), "file", "picture.png" } };
            return await who.PostAsync(U(path), form, Ct);
        }

        async Task<string?> Code(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("code").GetString();
        Task<HttpResponseMessage> Do(HttpClient who, Guid id, string step, object? body = null) => who.PostAsJsonAsync(U($"/api/letters/outgoing/{id}/{step}"), body ?? new { }, Ct);

        // One's signature: only with the password typed just now, and only one's own.
        Assert.Equal("sign_in_again", await Code(await Upload(signer, "/api/letters/signature", picture)));
        SignedIn(signer, 30);
        Assert.Equal("sign_in_again", await Code(await Upload(signer, "/api/letters/signature", picture)));
        SignedIn(signer, 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(signer, "/api/letters/signature", "GIF89a"u8.ToArray())).StatusCode);
        Assert.True((await Read<SignatureDto>(await Upload(signer, "/api/letters/signature", picture))).Exists);
        Assert.Equal(picture, await signer.GetByteArrayAsync(U("/api/letters/signature/picture"), Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(U("/api/letters/signature/picture"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await head.GetAsync(U("/api/letters/signature/picture"), Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(clerk, "/api/letters/stamps", picture)).StatusCode);
        SignedIn(head, 1);
        var stamp = await Read<StampDto>(await Upload(head, "/api/letters/stamps", picture));
        Assert.Equal(HttpStatusCode.Forbidden, (await clerk.GetAsync(U($"/api/letters/stamps/{stamp.Id}/picture"), Ct)).StatusCode); // using it is not having it

        async Task<OutgoingLetterDto> Numbered(bool confidential)
        {
            var letter = await Read<OutgoingLetterDto>(await signer.PostAsJsonAsync(U("/api/letters/outgoing"), new { companyId = company.Id, letter = new { kind = "Letter", language = "Amharic", toName = "Ministry",
                subject = "Secret plan", body = "ጽሑፍ", urgency = "Normal", confidential, enclosures = 0, signerId, signerTitle = "ዋና ሥራ አስኪያጅ" } }, Ct));
            (await Do(signer, letter.Id, "submit")).EnsureSuccessStatusCode();
            SignedIn(signer, 10);
            Assert.Equal("sign_in_again", await Code(await Do(signer, letter.Id, "sign")));
            SignedIn(signer, 0);
            Assert.NotNull((await Read<OutgoingLetterDto>(await Do(signer, letter.Id, "sign"))).SignedAt);
            Assert.Equal(HttpStatusCode.Conflict, (await Do(head, letter.Id, "finalise", new { stampId = stamp.Id })).StatusCode); // a number first
            return await Read<OutgoingLetterDto>(await Do(head, letter.Id, "number"));
        }

        var sent = await Numbered(confidential: false);

        // The signature used is the one given then, though its owner has taken it away since.
        (await signer.DeleteAsync(U("/api/letters/signature"), Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Do(clerk, sent.Id, "dispatch", new { channel = "Hand" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Do(clerk, sent.Id, "finalise", new { stampId = Guid.NewGuid() })).StatusCode);
        Assert.Equal((true, "Round stamp"), await Read<OutgoingLetterDto>(await Do(clerk, sent.Id, "finalise", new { stampId = stamp.Id })) is var done ? (done.HasPdf, done.StampName) : default);
        var pdf = await signer.GetByteArrayAsync(U($"/api/letters/outgoing/{sent.Id}/pdf"), Ct);
        Assert.Equal("%PDF-"u8.ToArray(), pdf.Take(5));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(U($"/api/letters/outgoing/{sent.Id}/pdf"), Ct)).StatusCode);
        (await Do(clerk, sent.Id, "dispatch", new { channel = "Hand" })).EnsureSuccessStatusCode();
        Assert.Equal((1, sent.Number), (await head.GetFromJsonAsync<List<StampDto>>(U($"/api/letters/stamps?companyId={company.Id}"), Ct))!.Select(x => (x.Uses, x.LastLetter)).Single());

        // Whoever holds it asks without an account, and gets no more than the paper says.
        using var anyone = factory.ClientFor(null);
        var check = (await anyone.GetFromJsonAsync<LetterCheckDto>(U($"/api/public/letters/{sent.CheckCode}"), Ct))!;
        Assert.Equal((sent.Number, "Ministry", "Secret plan", false, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pdf))), (check.Number, check.To, check.Subject, check.IsCancelled, check.Sha256));
        Assert.Equal(HttpStatusCode.NotFound, (await anyone.GetAsync(U($"/api/public/letters/{new string('A', 22)}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anyone.GetAsync(U($"/api/letters/outgoing/{sent.Id}/pdf"), Ct)).StatusCode);

        SignedIn(signer, 0);
        (await Upload(signer, "/api/letters/signature", picture)).EnsureSuccessStatusCode();
        var secret = await Numbered(confidential: true);
        (await Do(head, secret.Id, "cancel", new { note = "Not needed" })).EnsureSuccessStatusCode();
        check = (await anyone.GetFromJsonAsync<LetterCheckDto>(U($"/api/public/letters/{secret.CheckCode}"), Ct))!;
        Assert.Equal((secret.Number, true, true, null, null), (check.Number, check.IsCancelled, check.Confidential, check.To, check.Subject));
    }

    [Fact]
    public async Task Letters_are_found_however_they_are_spelled_by_those_who_may_open_them_and_overdue_ones_are_followed_up()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Found Letters PLC", Ct);
        var (head, _) = await UserAsync(admin, company.Id, "find.head", [.. Clerk, DocumentsPermissions.OutgoingRead, DocumentsPermissions.OutgoingEdit, DocumentsPermissions.Confidential]);
        var (clerk, _) = await UserAsync(admin, company.Id, "find.clerk", Clerk);
        var (reader, readerId) = await UserAsync(admin, company.Id, "find.reader", Staff);
        var (writer, _) = await UserAsync(admin, company.Id, "find.writer", Staff);
        var (_, signerId) = await UserAsync(admin, company.Id, "find.signer", [.. Staff, DocumentsPermissions.OutgoingSign]);
        async Task<string[]> Find(HttpClient who, string text) =>
            [.. (await who.GetFromJsonAsync<List<FoundLetterDto>>(U($"/api/letters/find?companyId={company.Id}&text={Uri.EscapeDataString(text)}"), Ct))!.Select(l => l.Subject).Order(StringComparer.Ordinal)];

        var greeting = await RegisterAsync(head, company.Id, Letter("የሠላምታ ደብዳቤ", replyBy: "2026-01-20"));
        var secret = await RegisterAsync(head, company.Id, Letter("የፀሐይ ኃይል 50%_ዕቅድ", confidential: true, replyBy: "2026-01-10", receivedOn: "2026-01-06"));
        await Read<IncomingLetterDto>(await head.PostAsJsonAsync(U($"/api/letters/incoming/{secret.Id}/dispatch"), new { to = new { userId = readerId }, replyBy = "2026-01-10" }, Ct));
        var draft = await Read<OutgoingLetterDto>(await writer.PostAsJsonAsync(U("/api/letters/outgoing"), new { companyId = company.Id, letter = new { kind = "Letter", language = "Amharic", toName = "Bank",
            subject = "Loan", body = "ሰላም ለእናንተ", urgency = "Normal", confidential = false, enclosures = 0, signerId } }, Ct));

        Assert.Equal(["የሠላምታ ደብዳቤ"], await Find(head, "ሰላም")); // another's draft is not found
        Assert.Equal(["Loan"], await Find(writer, "ሠላም")); // in the text of their own
        Assert.Equal(["የፀሐይ ኃይል 50%_ዕቅድ"], await Find(reader, "ጸሀይ ሀይል"));
        Assert.Empty(await Find(clerk, "ጸሀይ ሀይል"));
        Assert.Empty(await Find(clerk, secret.Number));
        Assert.Equal(["የፀሐይ ኃይል 50%_ዕቅድ"], await Find(head, "%_"));
        Assert.Equal(2, (await Find(head, "mor/77")).Length);
        Assert.Empty(await Find(head, "ሰ"));
        Assert.Empty(await Find(head, "nothing like it"));
        Assert.Equal(1, (await clerk.GetFromJsonAsync<IncomingLetterPageDto>(U($"/api/letters/incoming?companyId={company.Id}&show=all&search={Uri.EscapeDataString("ሰላምታ")}"), Ct))!.Total);

        // The longest overdue first; the clerk sees that a confidential one is late, not what it is.
        async Task<List<OverdueLetterDto>> Overdue(HttpClient who) => (await who.GetFromJsonAsync<List<OverdueLetterDto>>(U($"/api/letters/overdue?companyId={company.Id}"), Ct))!;
        Assert.Equal([(secret.Number, true), (greeting.Number, false)], (await Overdue(head)).Select(l => (l.Number, l.CanRemind))); // the office still has the second
        Assert.Equal((true, null, null, false), (await Overdue(clerk))[0] is var late ? (late.Hidden, late.Subject, late.Holder, late.CanRemind) : default);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(U($"/api/letters/overdue?companyId={company.Id}"), Ct)).StatusCode);

        Task<HttpResponseMessage> Remind(HttpClient who, Guid id) => who.PostAsync(U($"/api/letters/incoming/{id}/remind"), null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await Remind(clerk, secret.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Remind(head, greeting.Id)).StatusCode);
        Assert.Equal("Reminded", (await Read<IncomingLetterDto>(await Remind(head, secret.Id))).Movements[^1].Kind);
        Assert.Equal(HttpStatusCode.Conflict, (await Remind(head, secret.Id)).StatusCode); // once is enough for today
        Assert.True((await Overdue(head))[0] is { LastRemindedAt: not null, CanRemind: false });

        // The registers, in the order of the numbers.
        async Task<HttpResponseMessage> Register(HttpClient who, string kind, string from = "2026-01-01", string to = "2026-01-31") =>
            await who.GetAsync(U($"/api/letters/register?companyId={company.Id}&kind={kind}&from={from}&to={to}"), Ct);
        var rows = await Read<List<RegisterRowDto>>(await Register(clerk, "Incoming"));
        Assert.Equal([(greeting.Number, "MOR/77", false), (secret.Number, null, true)], rows.Select(l => (l.Number, l.Reference, l.Hidden)));
        Assert.Equal((null, null), (rows[1].Party, rows[1].Person));
        Assert.Equal("Test find.reader", (await Read<List<RegisterRowDto>>(await Register(head, "Incoming")))[1].Person);
        Assert.Empty(await Read<List<RegisterRowDto>>(await Register(head, "Incoming", "2026-02-01", "2026-02-28")));
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(head, "Incoming", "2026-02-01", "2026-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Register(clerk, "Letters")).StatusCode); // they read only the other register
        Assert.Empty(await Read<List<RegisterRowDto>>(await Register(head, "Letters", "2026-01-01", "2027-12-31"))); // a draft is in no register

        var conditions = await admin.GetStringAsync(U("/api/core/alerts/conditions"), Ct);
        Assert.Contains("documents.overdue-letters", conditions, StringComparison.Ordinal);
        Assert.NotEqual(Guid.Empty, draft.Id);
    }
}
