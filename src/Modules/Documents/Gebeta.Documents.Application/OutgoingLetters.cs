using System.Security.Cryptography;
using Gebeta.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Documents.Application;

/// <summary>A letter as its writer sends it: departments and people by id.</summary>
public sealed record OutgoingInput(OutgoingKind Kind, LetterLanguage Language, Guid? FromDepartmentId, string? ToName, string? ToAddress, IReadOnlyList<RecipientInput>? To,
    IReadOnlyList<RecipientInput>? Copies, string? OutsideCopies, string? Subject, string? Body, LetterUrgency Urgency, bool Confidential, int Enclosures,
    IReadOnlyList<Guid>? ReviewerIds, Guid SignerId, string? SignerTitle);

public sealed record WriteOutgoingCommand(Guid CompanyId, Guid? InReplyToId, OutgoingInput Letter) : ICommand<OutgoingLetterDto>;

public sealed record CorrectOutgoingCommand(Guid Id, OutgoingInput Letter) : ICommand<OutgoingLetterDto>;

public enum OutgoingStep
{
    Submit,
    TakeBack,
    Approve,
    SendBack,
    Sign,
    Number,
    Finalise,
    Dispatch,
    Deliver,
    Cancel,
}

/// <param name="StampId">For the final PDF: the stamp to put on it, or none.</param>
/// <param name="OnPaper">For dispatching: signed and stamped on paper.</param>
/// <param name="Site">The address of this Gebeta, for the QR code of the final PDF.</param>
/// <param name="InstitutionPart">What names the institution in that address, before the code: empty with one institution, <c>alpha/</c> with several.</param>
public sealed record OutgoingStepCommand(Guid Id, OutgoingStep Step, string? Note, LetterChannel? Channel = null, DateOnly? On = null, Guid? StampId = null, bool OnPaper = false, string? Site = null, string InstitutionPart = "") : ICommand<OutgoingLetterDto>;

public sealed record GetOutgoingQuery(Guid Id) : IQuery<OutgoingLetterDto>;

public sealed record LetterFile(string Name, byte[] Content);

public sealed record OutgoingPdfQuery(Guid Id) : IQuery<LetterFile>;

public sealed record CheckLetterQuery(string Code) : IQuery<LetterCheckDto>;

/// <summary>The register: letters and memos approved by their signer, and every one that has a number.</summary>
/// <param name="Filter">Show is open (waiting for a number or dispatch), all, or a status. The dates are of the letter.</param>
public sealed record ListOutgoingQuery(Guid CompanyId, OutgoingKind? Kind, LetterFilter Filter) : IQuery<OutgoingLetterPageDto>;

public enum MyOutgoingBox
{
    /// <summary>For the user's approval.</summary>
    Waiting,

    /// <summary>The user wrote them.</summary>
    Written,

    /// <summary>Memos and copies sent to the user.</summary>
    Received,
}

public sealed record MyOutgoingQuery(Guid CompanyId, MyOutgoingBox Box, int Page) : IQuery<OutgoingLetterPageDto>;

/// <summary>What was written in answer to an incoming letter, as far as the user may open it.</summary>
public sealed record AnswersQuery(Guid IncomingId) : IQuery<IReadOnlyList<OutgoingLetterRowDto>>;

public interface IOutgoingRepository
{
    Task<OutgoingLetter?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The letter as saved now, locked until the transaction ends.</summary>
    Task<OutgoingLetter?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="reader">Whose eyes the search uses; null sees every letter.</param>
    Task<(IReadOnlyList<OutgoingLetter> Items, int Total)> ListAsync(Guid companyId, OutgoingKind? kind, LetterFilter filter, Actor? reader, int pageSize, CancellationToken cancellationToken);

    Task<(IReadOnlyList<OutgoingLetter> Items, int Total)> ListOfAsync(Guid companyId, Actor reader, MyOutgoingBox box, int page, int pageSize, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutgoingLetter>> AnswersToAsync(Guid incomingId, CancellationToken cancellationToken);

    void Add(OutgoingLetter letter);

    Task<OutgoingLetter?> FindByCodeAsync(string checkCode, CancellationToken cancellationToken);

    /// <summary>A letter that was signed with this picture and has no final PDF yet.</summary>
    Task<bool> NeedsSignatureAsync(Guid fileId, CancellationToken cancellationToken);
}

/// <summary>Letters and memos the company writes (docs/modules/documents.md).</summary>
public sealed class OutgoingHandler(IOutgoingRepository letters, ILetterRepository incoming, IDocumentsNumbers numbers, LetterAccess access, ICompanyUsers people,
    IPermissionChecker permissions, ISealRepository seals, IFileVault vault, ILetterPdf pdf, ICompanyDirectory companies, IDocumentsUnitOfWork unitOfWork, INotifier notifier, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<WriteOutgoingCommand, OutgoingLetterDto>, ICommandHandler<CorrectOutgoingCommand, OutgoingLetterDto>, ICommandHandler<OutgoingStepCommand, OutgoingLetterDto>,
      IQueryHandler<GetOutgoingQuery, OutgoingLetterDto>, IQueryHandler<OutgoingPdfQuery, LetterFile>, IQueryHandler<CheckLetterQuery, LetterCheckDto>, IQueryHandler<ListOutgoingQuery, OutgoingLetterPageDto>, IQueryHandler<MyOutgoingQuery, OutgoingLetterPageDto>,
      IQueryHandler<AnswersQuery, IReadOnlyList<OutgoingLetterRowDto>>
{
    /// <summary>OUT/0001/2019, counted again from 1 each Ethiopian year. Memos have a series of their own, so the register of what left the company has no holes.</summary>
    public const string LetterPattern = "OUT/.####./.EYYYY";

    public const string MemoPattern = "MEMO/.####./.EYYYY";

    private const int PageSize = 50;
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Addis).DateTime);

    public async Task<Result<OutgoingLetterDto>> Handle(WriteOutgoingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await ActorAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        IncomingLetter? answers = null;
        if (command.InReplyToId is { } answered)
        {
            answers = await incoming.GetAsync(answered, cancellationToken).ConfigureAwait(false);
            if (answers is null || answers.CompanyId != command.CompanyId || !await access.MayOpenAsync(answers, actor, cancellationToken).ConfigureAwait(false))
            {
                return Error.NotFound("Letter", answered);
            }
        }

        var details = await DetailsAsync(command.CompanyId, command.Letter, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        var written = OutgoingLetter.Write(command.CompanyId, details.Value, answers, actor, clock.GetUtcNow());
        if (written.IsFailure)
        {
            return written.Error!;
        }

        var letter = written.Value;
        letter.CreatedAt = clock.GetUtcNow();
        letter.CreatedBy = currentUser.Username;
        letters.Add(letter);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(letter, actor);
    }

    public Task<Result<OutgoingLetterDto>> Handle(CorrectOutgoingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async (letter, actor) =>
        {
            var details = await DetailsAsync(letter.CompanyId, command.Letter, cancellationToken).ConfigureAwait(false);
            var answered = letter.InReplyToId is { } id ? await incoming.GetAsync(id, cancellationToken).ConfigureAwait(false) : null;
            return details.IsFailure ? Result.Failure(details.Error!) : letter.Correct(details.Value, answered is { Confidential: true }, actor);
        }, null, cancellationToken);
    }

    public Task<Result<OutgoingLetterDto>> Handle(OutgoingStepCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (note, now) = (command.Note ?? string.Empty, clock.GetUtcNow());
        return ChangeAsync(command.Id, async (letter, actor) => command.Step switch
        {
            OutgoingStep.Submit => letter.Submit(actor, now),
            OutgoingStep.TakeBack => letter.TakeBack(actor, now),
            OutgoingStep.Approve or OutgoingStep.Sign when letter.CanApprove(actor) && letter.WaitsForSigner
                && !await permissions.HasPermissionAsync(DocumentsPermissions.OutgoingSign, cancellationToken).ConfigureAwait(false) =>
                Result.Failure(Error.Conflict("You may no longer sign letters. Send the letter back, so its writer can choose another signer.")),
            OutgoingStep.Approve => letter.Approve(note, actor, now),
            OutgoingStep.Sign => await SignAsync(letter, note, actor, now, cancellationToken).ConfigureAwait(false),
            OutgoingStep.SendBack => letter.SendBack(note, actor, now),
            OutgoingStep.Number => await NumberAsync(letter, actor, now, cancellationToken).ConfigureAwait(false),
            OutgoingStep.Finalise => await FinaliseAsync(letter, command.StampId, command.Site, command.InstitutionPart, actor, now, cancellationToken).ConfigureAwait(false),
            OutgoingStep.Dispatch => letter.Dispatch(command.Channel, command.OnPaper, note, Today, actor, now),
            OutgoingStep.Deliver => letter.RecordDelivery(note, command.On ?? Today, Today, actor, now),
            OutgoingStep.Cancel => letter.Cancel(note, actor, now),
            _ => Result.Failure(Error.Validation("Unknown step.")),
        }, command.Step, cancellationToken);
    }

    public async Task<Result<OutgoingLetterDto>> Handle(GetOutgoingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var letter = await letters.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return letter is not null && await OpenAsync(letter, cancellationToken).ConfigureAwait(false) is { } actor ? ToDto(letter, actor) : Error.NotFound("Letter", query.Id);
    }

    /// <summary>The final PDF, for whoever may open the letter.</summary>
    public async Task<Result<LetterFile>> Handle(OutgoingPdfQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var letter = await letters.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return letter?.PdfFileId is { } file && await OpenAsync(letter, cancellationToken).ConfigureAwait(false) is not null
            && await vault.ReadAsync(file, cancellationToken).ConfigureAwait(false) is { } bytes
            ? new LetterFile($"{letter.Number!.Replace('/', '-')}.pdf", bytes) : Error.NotFound("PDF of letter", query.Id);
    }

    /// <summary>For whoever holds the letter: no sign-in, only the code from its QR code.</summary>
    public async Task<Result<LetterCheckDto>> Handle(CheckLetterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Code is not { Length: 22 } || await letters.FindByCodeAsync(query.Code, cancellationToken).ConfigureAwait(false) is not { } l)
        {
            return new Error("not_found", "No letter has this code.");
        }

        var company = await companies.GetAsync(l.CompanyId, cancellationToken).ConfigureAwait(false);
        return new LetterCheckDto(company?.Name ?? string.Empty, l.Kind.ToString(), l.Number!, l.LetterDate!.Value, l.Status == OutgoingStatus.Cancelled, l.Confidential,
            l.Confidential ? null : l.Kind == OutgoingKind.Letter ? l.ToName : string.Join(", ", l.To.Select(t => t.DepartmentName ?? t.UserName)), l.Confidential ? null : l.Subject,
            l.SignerName, l.SignerTitle, l.SignedAt, l.StampName, l.SentOn, l.PdfSha256);
    }

    public async Task<Result<OutgoingLetterPageDto>> Handle(ListOutgoingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var all = await access.SeesConfidentialAsync(cancellationToken).ConfigureAwait(false);
        var (items, total) = await letters.ListAsync(query.CompanyId, query.Kind, query.Filter, all ? null : actor, PageSize, cancellationToken).ConfigureAwait(false);
        return new OutgoingLetterPageDto(items.Select(l => ToRow(l, hidden: l.Confidential && !all && !l.IsKnownTo(actor))).ToList(), total);
    }

    public async Task<Result<OutgoingLetterPageDto>> Handle(MyOutgoingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var (items, total) = await letters.ListOfAsync(query.CompanyId, actor, query.Box, query.Page, PageSize, cancellationToken).ConfigureAwait(false);
        return new OutgoingLetterPageDto(items.Select(l => ToRow(l, hidden: false)).ToList(), total);
    }

    public async Task<Result<IReadOnlyList<OutgoingLetterRowDto>>> Handle(AnswersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await incoming.GetAsync(query.IncomingId, cancellationToken).ConfigureAwait(false) is not { } letter
            || await ActorAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor
            || !await access.MayOpenAsync(letter, actor, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Letter", query.IncomingId);
        }

        var rows = new List<OutgoingLetterRowDto>();
        foreach (var answer in await letters.AnswersToAsync(letter.Id, cancellationToken).ConfigureAwait(false))
        {
            if (await access.MayOpenAsync(answer, actor, cancellationToken).ConfigureAwait(false))
            {
                rows.Add(ToRow(answer, hidden: false));
            }
        }

        return rows;
    }

    private async Task<Result> NumberAsync(OutgoingLetter letter, Actor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Asked first: a number taken from the series for a letter that may not have one would be a hole.
        if (!letter.CanNumber(actor))
        {
            return Result.Failure(Error.Conflict("The office gives a letter its number once, after its signer has approved it."));
        }

        var (type, pattern) = letter.Kind == OutgoingKind.Memo ? ("Internal Memo", MemoPattern) : ("Outgoing Letter", LetterPattern);
        return letter.AssignNumber(await numbers.NextAsync(letter.CompanyId, type, pattern, Today, cancellationToken).ConfigureAwait(false), NewCode(), Today, actor, now);
    }

    /// <summary>128 random bits in 22 characters that may stand in an address.</summary>
    private static string NewCode() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>A signature needs the password typed just now, so a computer left open cannot sign.</summary>
    private async Task<Result> SignAsync(OutgoingLetter letter, string? note, Actor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!letter.CanApprove(actor) || !letter.WaitsForSigner)
        {
            return Result.Failure(Error.Conflict("The letter is not waiting for your signature."));
        }

        if (!SignatureHandler.SignedInJustNow(currentUser, now))
        {
            return Result.Failure(SignatureHandler.SignInAgain);
        }

        return await seals.SignatureOfAsync(actor.UserId, cancellationToken).ConfigureAwait(false) is { } signature
            ? letter.Approve(note, actor, now, signature.FileId)
            : Result.Failure(Error.Conflict("Put your signature in Gebeta first, under For me, My signature; or approve the letter and sign it on paper."));
    }

    private async Task<Result> FinaliseAsync(OutgoingLetter letter, Guid? stampId, string? site, string institutionPart, Actor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!letter.CanFinalise(actor))
        {
            return Result.Failure(Error.Conflict("The office makes the final PDF once, of a letter that its signer signed here and that has a number."));
        }

        var stamp = stampId is { } id ? await seals.StampAsync(id, cancellationToken).ConfigureAwait(false) : null;
        if (stampId is not null && (stamp is null || stamp.CompanyId != letter.CompanyId || !stamp.IsActive))
        {
            return Result.Failure(Error.Validation("This stamp is not in use."));
        }

        if (await vault.ReadAsync(letter.SignatureFileId!.Value, cancellationToken).ConfigureAwait(false) is not { } signature)
        {
            return Result.Failure(Error.Conflict("The picture of the signature is missing from the files database. Send the letter back to be signed again."));
        }

        var stampPicture = stamp is null ? null : await vault.ReadAsync(stamp.FileId, cancellationToken).ConfigureAwait(false);
        if (stamp is not null && stampPicture is null)
        {
            return Result.Failure(Error.Conflict("The picture of the stamp is missing from the files database."));
        }

        var company = await companies.GetAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false);
        var names = (await access.DirectoryAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false)).Departments;
        string Named(Guid? departmentId, string? name) =>
            (letter.Language == LetterLanguage.Amharic ? names.FirstOrDefault(d => d.Id == departmentId)?.NameAmharic : null) ?? name ?? string.Empty;
        var bytes = pdf.Draw(new LetterSheet(company?.Name ?? string.Empty, company?.Tin ?? string.Empty, letter,
            letter.Kind == OutgoingKind.Letter ? letter.ToName ?? string.Empty : string.Join(", ", letter.To.Select(t => Named(t.DepartmentId, t.DepartmentName ?? t.UserName))),
            Named(letter.FromDepartmentId, letter.FromDepartmentName),
            [.. letter.OutsideCopies?.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [], .. letter.Copies.Select(c => Named(c.DepartmentId, c.DepartmentName ?? c.UserName))],
            signature, stampPicture, string.IsNullOrWhiteSpace(site) ? null : $"{site.TrimEnd('/')}/v/{institutionPart}{letter.CheckCode}"));

        // Before the letter that names it. Should the letter then not be saved, the file belongs to nothing and harms nothing.
        return letter.Finalise(await vault.SaveAsync(bytes, cancellationToken).ConfigureAwait(false), Convert.ToHexStringLower(SHA256.HashData(bytes)), stamp, actor, now);
    }

    /// <summary>Turns the ids into departments and people of the company who can open letters, and checks that the signer may sign.</summary>
    private async Task<Result<OutgoingDetails>> DetailsAsync(Guid companyId, OutgoingInput? input, CancellationToken cancellationToken)
    {
        if (input is null)
        {
            return Error.Validation("Write the letter.");
        }

        var directory = await access.DirectoryAsync(companyId, cancellationToken).ConfigureAwait(false);
        var (to, copies) = (new List<Recipient>(), new List<Recipient>());
        foreach (var (list, wanted) in new[] { (to, input.Kind == OutgoingKind.Memo ? input.To : null), (copies, input.Copies) })
        {
            foreach (var one in wanted ?? [])
            {
                var found = directory.Find(one);
                if (found.IsFailure)
                {
                    return found.Error!;
                }

                list.Add(found.Value);
            }
        }

        Recipient? from = null;
        if (input.FromDepartmentId is { } departmentId)
        {
            if (directory.Departments.FirstOrDefault(d => d.Id == departmentId) is not { } department)
            {
                return Error.NotFound("Department", departmentId);
            }

            from = new Recipient(department.Id, department.Name, null, null);
        }

        var reviewers = new List<Person>();
        foreach (var id in input.ReviewerIds ?? [])
        {
            if (directory.People.FirstOrDefault(p => p.Id == id) is not { } reviewer)
            {
                return Error.Validation("A reviewer cannot open letters in this company.");
            }

            reviewers.Add(new Person(reviewer.Id, reviewer.Name));
        }

        var signers = await people.ListAsync(companyId, DocumentsPermissions.OutgoingSign, cancellationToken).ConfigureAwait(false);
        return signers.FirstOrDefault(p => p.Id == input.SignerId) is { } signer && directory.People.Any(p => p.Id == signer.Id)
            ? new OutgoingDetails(input.Kind, input.Language, from, input.ToName, input.ToAddress, to, copies, input.OutsideCopies, input.Subject ?? string.Empty, input.Body ?? string.Empty,
                input.Urgency, input.Confidential, input.Enclosures, reviewers, new Person(signer.Id, signer.Name), input.SignerTitle)
            : Error.Validation("Choose someone who may sign letters.");
    }

    /// <summary>Loads the letter locked, checks it may be opened, makes the change and tells whoever it now concerns.</summary>
    private async Task<Result<OutgoingLetterDto>> ChangeAsync(Guid id, Func<OutgoingLetter, Actor, Task<Result>> change, OutgoingStep? step, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var letter = await letters.GetForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
        if (letter is null || await OpenAsync(letter, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Letter", id);
        }

        var changed = await change(letter, actor).ConfigureAwait(false);
        if (changed.IsFailure)
        {
            return changed.Error!;
        }

        letter.ModifiedAt = clock.GetUtcNow();
        letter.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (step is { } done)
        {
            await TellAsync(letter, done, actor, cancellationToken).ConfigureAwait(false);
        }

        return ToDto(letter, actor);
    }

    private async Task TellAsync(OutgoingLetter letter, OutgoingStep step, Actor by, CancellationToken cancellationToken)
    {
        var directory = await access.DirectoryAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false);
        var writer = directory.People.Where(p => p.Id == letter.WrittenBy).ToList();
        var told = new HashSet<Guid> { by.UserId };

        async Task Tell(IEnumerable<CompanyUser> whom, string title)
        {
            // A confidential letter's subject stays inside the letter.
            var message = new NotificationMessage(letter.Number is null ? title : $"{title}: {letter.Number}", letter.Confidential ? "Confidential · ሚስጥራዊ" : letter.Subject, "OutgoingLetter",
                letter.Id, letter.Urgency == LetterUrgency.Normal ? NotificationSeverity.Info : letter.Urgency == LetterUrgency.Urgent ? NotificationSeverity.Warning : NotificationSeverity.Critical);
            foreach (var person in whom.Where(p => told.Add(p.Id)))
            {
                await notifier.NotifyUserAsync(letter.CompanyId, person.Username, message, cancellationToken).ConfigureAwait(false);
            }
        }

        switch (step)
        {
            case OutgoingStep.Submit or OutgoingStep.Approve when letter.WaitingForId is { } next:
                await Tell(directory.People.Where(p => p.Id == next), "Letter for your approval · ለእርስዎ ይሁንታ የቀረበ ደብዳቤ").ConfigureAwait(false);
                break;
            case OutgoingStep.Approve or OutgoingStep.Sign:
                var office = await people.ListAsync(letter.CompanyId, DocumentsPermissions.OutgoingEdit, cancellationToken).ConfigureAwait(false);
                if (letter.Confidential)
                {
                    var trusted = await people.ListAsync(letter.CompanyId, DocumentsPermissions.Confidential, cancellationToken).ConfigureAwait(false);
                    office = office.Where(o => trusted.Any(p => p.Id == o.Id)).ToList();
                }

                await Tell(office, "Letter waiting for a number · ቁጥር የሚጠብቅ ደብዳቤ").ConfigureAwait(false);
                await Tell(writer, "Your letter was approved · ደብዳቤዎ ጸድቋል").ConfigureAwait(false);
                break;
            case OutgoingStep.SendBack:
                await Tell(writer, "Your letter was sent back · ደብዳቤዎ ለማስተካከያ ተመልሷል").ConfigureAwait(false);
                break;
            case OutgoingStep.Dispatch:
                await Tell(letter.To.SelectMany(directory.Readers), "New memo · አዲስ የውስጥ ማስታወሻ").ConfigureAwait(false);
                await Tell(letter.Copies.SelectMany(directory.Readers), "Copy of a letter · የደብዳቤ ግልባጭ").ConfigureAwait(false);
                await Tell(writer, "Your letter was dispatched · ደብዳቤዎ ተልኳል").ConfigureAwait(false);
                break;
            case OutgoingStep.Cancel:
                await Tell(writer, "Your letter was cancelled · ደብዳቤዎ ተሰርዟል").ConfigureAwait(false);
                break;
            default:
                break;
        }
    }

    private Task<Actor?> ActorAsync(Guid companyId, CancellationToken cancellationToken) => access.ActorAsync(companyId, cancellationToken, DocumentsPermissions.OutgoingEdit);

    private async Task<Actor?> OpenAsync(OutgoingLetter letter, CancellationToken cancellationToken) =>
        await ActorAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false) is { } actor
            && await access.MayOpenAsync(letter, actor, cancellationToken).ConfigureAwait(false) ? actor : null;

    private static RecipientDto ToDto(Recipient r) => new(r.DepartmentId, r.DepartmentName, r.UserId, r.UserName);

    private static OutgoingLetterRowDto ToRow(OutgoingLetter l, bool hidden) => new(l.Id, l.Kind.ToString(), l.Number, l.LetterDate, l.Status.ToString(), l.Confidential, hidden,
        hidden ? null : l.ToName, hidden ? [] : l.To.Select(ToDto).ToList(), hidden ? null : l.Subject, l.Urgency.ToString(), hidden ? null : l.FromDepartmentName,
        hidden ? null : l.WrittenByName, hidden ? null : l.WaitingForName, l.SentOn, l.DeliveredOn);

    private static OutgoingLetterDto ToDto(OutgoingLetter l, Actor by) => new(l.Id, l.CompanyId, l.Kind.ToString(), l.Language.ToString(), l.Status.ToString(), l.Number, l.LetterDate,
        l.FromDepartmentId, l.FromDepartmentName, l.ToName, l.ToAddress, l.To.Select(ToDto).ToList(), l.Copies.Select(ToDto).ToList(), l.OutsideCopies, l.Subject, l.Body,
        l.Urgency.ToString(), l.Confidential, l.Enclosures, l.InReplyToId, l.InReplyToNumber, l.WrittenBy, l.WrittenByName, l.Reviewers.Select(r => new PersonChoiceDto(r.Id, r.Name)).ToList(),
        new PersonChoiceDto(l.SignerId, l.SignerName), l.SignerTitle, l.WaitingForName, l.ApprovedAt, l.Channel?.ToString(), l.SentOn, l.DeliveredOn, l.ReceivedBy,
        l.SignedAt, l.StampName, l.PdfFileId is not null, l.CheckCode,
        l.Movements.Select(m => new MovementDto(m.At, m.Kind.ToString(), m.By, m.To is null ? null : ToDto(m.To), m.Note)).ToList(),
        new OutgoingActionsDto(l.CanCorrect(by), l.CanCorrect(by), l.CanTakeBack(by), l.CanApprove(by), l.CanApprove(by) && l.WaitsForSigner, l.CanSendBack(by), l.CanNumber(by), l.CanFinalise(by), l.CanDispatch(by), l.CanRecordDelivery(by), l.CanCancel(by)));
}
