using Gebeta.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Documents.Application;

public interface IDocumentsUnitOfWork : IUnitOfWork;

public interface IDocumentsNumbers : IDocumentNumbers;

/// <summary>A department or a person, by id.</summary>
public sealed record RecipientInput(Guid? DepartmentId, Guid? UserId);

public sealed record RegisterLetterCommand(Guid CompanyId, LetterDetails Letter) : ICommand<IncomingLetterDto>;

public sealed record CorrectLetterCommand(Guid Id, LetterDetails Letter) : ICommand<IncomingLetterDto>;

public sealed record DispatchLetterCommand(Guid Id, RecipientInput To, IReadOnlyList<RecipientInput>? Copies, DateOnly? ReplyBy, string? Note) : ICommand<IncomingLetterDto>;

public sealed record ForwardLetterCommand(Guid Id, RecipientInput To, string? Note) : ICommand<IncomingLetterDto>;

public enum LetterStep
{
    Accept,
    Return,
    Close,
    Reopen,
    Cancel,
    Remind,
}

/// <summary>A step that needs at most a note.</summary>
public sealed record LetterStepCommand(Guid Id, LetterStep Step, string? Note) : ICommand<IncomingLetterDto>;

public sealed record GetLetterQuery(Guid Id) : IQuery<IncomingLetterDto>;

/// <param name="Show">open, overdue, all, or a status.</param>
public sealed record LetterFilter(string? Show, string? Search, DateOnly? From, DateOnly? To, int Page);

/// <summary>The register, for the office.</summary>
public sealed record ListLettersQuery(Guid CompanyId, LetterFilter Filter) : IQuery<IncomingLetterPageDto>;

/// <summary>Letters of the current user: those waiting for them, or all that were ever sent or copied to them.</summary>
public sealed record MyLettersQuery(Guid CompanyId, bool All, int Page) : IQuery<IncomingLetterPageDto>;

public sealed record RecipientChoicesQuery(Guid CompanyId) : IQuery<RecipientChoicesDto>;

public interface ILetterRepository
{
    Task<IncomingLetter?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The letter as saved now, locked until the transaction ends.</summary>
    Task<IncomingLetter?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="reader">Whose eyes the search uses: a confidential letter hidden from them is found only by its number. Null sees every letter.</param>
    Task<(IReadOnlyList<IncomingLetter> Items, int Total)> ListAsync(Guid companyId, LetterFilter filter, DateOnly today, Actor? reader, int pageSize, CancellationToken cancellationToken);

    Task<(IReadOnlyList<IncomingLetter> Items, int Total)> ListOfAsync(Guid companyId, Actor reader, bool all, int page, int pageSize, CancellationToken cancellationToken);

    void Add(IncomingLetter letter);
}

/// <summary>Who the current user is to a company's letters, and which they may open.</summary>
public sealed class LetterAccess(ICompanyAccess companies, ICompanyUsers people, IDepartmentDirectory departments, IPermissionChecker permissions)
{
    private static readonly string[] IncomingOffice = [DocumentsPermissions.IncomingEdit, DocumentsPermissions.IncomingCreate, DocumentsPermissions.IncomingCancel];

    /// <param name="office">The permission that makes the user the office for outgoing letters; without it, any of those for incoming ones (each address asks for its own).</param>
    public async Task<Actor?> ActorAsync(Guid companyId, CancellationToken cancellationToken, string? office = null)
    {
        if (!await companies.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false) || await people.CurrentAsync(cancellationToken).ConfigureAwait(false) is not { } me)
        {
            return null;
        }

        var led = (await departments.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(d => d.IsActive && d.IsLedBy(me.Id)).Select(d => d.Id).ToList();
        var isOffice = false;
        foreach (var permission in office is null ? IncomingOffice : [office])
        {
            isOffice = isOffice || await permissions.HasPermissionAsync(permission, cancellationToken).ConfigureAwait(false);
        }

        return new Actor(me.Id, me.Name, led, isOffice);
    }

    public Task<bool> SeesConfidentialAsync(CancellationToken cancellationToken) => permissions.HasPermissionAsync(DocumentsPermissions.Confidential, cancellationToken);

    /// <summary>It was sent to them; or they see the register, and it is not confidential or they may see those too.</summary>
    public async Task<bool> MayOpenAsync(IncomingLetter letter, Actor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        return letter.WasSentTo(actor)
            || (await permissions.HasPermissionAsync(DocumentsPermissions.IncomingRead, cancellationToken).ConfigureAwait(false)
                && (!letter.Confidential || await SeesConfidentialAsync(cancellationToken).ConfigureAwait(false)));
    }

    /// <summary>They wrote it, approved it or received it; or they see the register and it is there (a draft is not), under the same rule for confidential ones.</summary>
    public async Task<bool> MayOpenAsync(OutgoingLetter letter, Actor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letter);
        return letter.IsKnownTo(actor)
            || (letter.IsInRegister && await permissions.HasPermissionAsync(DocumentsPermissions.OutgoingRead, cancellationToken).ConfigureAwait(false)
                && (!letter.Confidential || await SeesConfidentialAsync(cancellationToken).ConfigureAwait(false)));
    }

    internal async Task<LetterDirectory> DirectoryAsync(Guid companyId, CancellationToken cancellationToken) =>
        new(await departments.ListAsync(companyId, cancellationToken).ConfigureAwait(false),
            await people.ListAsync(companyId, DocumentsPermissions.LettersWork, cancellationToken).ConfigureAwait(false));
}

/// <summary>Incoming letters (docs/modules/documents.md).</summary>
public sealed class LettersHandler(ILetterRepository letters, IDocumentsNumbers numbers, LetterAccess access, ICompanyUsers people,
    IDocumentsUnitOfWork unitOfWork, INotifier notifier, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<RegisterLetterCommand, IncomingLetterDto>, ICommandHandler<CorrectLetterCommand, IncomingLetterDto>, ICommandHandler<DispatchLetterCommand, IncomingLetterDto>,
      ICommandHandler<ForwardLetterCommand, IncomingLetterDto>, ICommandHandler<LetterStepCommand, IncomingLetterDto>, IQueryHandler<GetLetterQuery, IncomingLetterDto>,
      IQueryHandler<ListLettersQuery, IncomingLetterPageDto>, IQueryHandler<MyLettersQuery, IncomingLetterPageDto>, IQueryHandler<RecipientChoicesQuery, RecipientChoicesDto>
{
    /// <summary>IN/0001/2019: counted again from 1 each Ethiopian year. A company can set its own pattern for "Incoming Letter".</summary>
    public const string NumberPattern = "IN/.####./.EYYYY";

    private const int PageSize = 50;
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Addis).DateTime);

    public async Task<Result<IncomingLetterDto>> Handle(RegisterLetterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await access.ActorAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var registered = IncomingLetter.Register(command.CompanyId, command.Letter, actor, Today, clock.GetUtcNow());
        if (registered.IsFailure)
        {
            return registered.Error!;
        }

        var letter = registered.Value;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // By the day it is registered, not the day it arrived, so the numbers of a year follow the order of the register.
        letter.AssignNumber(await numbers.NextAsync(command.CompanyId, "Incoming Letter", NumberPattern, Today, cancellationToken).ConfigureAwait(false));
        letter.CreatedAt = clock.GetUtcNow();
        letter.CreatedBy = currentUser.Username;
        letters.Add(letter);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(letter, actor);
    }

    public Task<Result<IncomingLetterDto>> Handle(CorrectLetterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, (letter, actor) => Task.FromResult(letter.Correct(command.Letter, actor, Today)), null, cancellationToken);
    }

    public Task<Result<IncomingLetterDto>> Handle(DispatchLetterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async (letter, actor) =>
        {
            var directory = await access.DirectoryAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false);
            var copies = new List<Recipient>();
            foreach (var copy in command.Copies ?? [])
            {
                var found = directory.Find(copy);
                if (found.IsFailure)
                {
                    return Result.Failure(found.Error!);
                }

                copies.Add(found.Value);
            }

            var to = directory.Find(command.To);
            return to.IsFailure ? Result.Failure(to.Error!) : letter.Dispatch(to.Value, copies, command.ReplyBy, command.Note, actor, clock.GetUtcNow());
        }, "New letter · አዲስ ደብዳቤ", cancellationToken);
    }

    public Task<Result<IncomingLetterDto>> Handle(ForwardLetterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async (letter, actor) =>
        {
            var to = (await access.DirectoryAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false)).Find(command.To);
            return to.IsFailure ? Result.Failure(to.Error!) : letter.Forward(to.Value, command.Note, actor, clock.GetUtcNow());
        }, "New letter · አዲስ ደብዳቤ", cancellationToken);
    }

    public Task<Result<IncomingLetterDto>> Handle(LetterStepCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (note, now) = (command.Note ?? string.Empty, clock.GetUtcNow());
        return ChangeAsync(command.Id, (letter, actor) => Task.FromResult(command.Step switch
        {
            LetterStep.Accept => letter.Accept(actor, now),
            LetterStep.Return => letter.Return(note, actor, now),
            LetterStep.Close => letter.Close(note, actor, now),
            LetterStep.Reopen => letter.Reopen(note, actor, now),
            LetterStep.Cancel => letter.Cancel(note, actor, now),
            LetterStep.Remind => letter.Remind(actor, Today, now),
            _ => Result.Failure(Error.Validation("Unknown step.")),
        }), command.Step switch { LetterStep.Return => "Letter returned · የተመለሰ ደብዳቤ", LetterStep.Reopen => "Letter reopened · እንደገና የተከፈተ ደብዳቤ", LetterStep.Remind => "Overdue letter · ጊዜው ያለፈ ደብዳቤ", _ => null }, cancellationToken);
    }

    public async Task<Result<IncomingLetterDto>> Handle(GetLetterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var letter = await letters.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return letter is not null && await OpenAsync(letter, cancellationToken).ConfigureAwait(false) is { } actor ? ToDto(letter, actor) : Error.NotFound("Letter", query.Id);
    }

    public async Task<Result<IncomingLetterPageDto>> Handle(ListLettersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var all = await access.SeesConfidentialAsync(cancellationToken).ConfigureAwait(false);
        var (items, total) = await letters.ListAsync(query.CompanyId, query.Filter, Today, all ? null : actor, PageSize, cancellationToken).ConfigureAwait(false);
        return new IncomingLetterPageDto(items.Select(l => ToRow(l, hidden: l.Confidential && !all && !l.WasSentTo(actor))).ToList(), total);
    }

    public async Task<Result<IncomingLetterPageDto>> Handle(MyLettersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var (items, total) = await letters.ListOfAsync(query.CompanyId, actor, query.All, query.Page, PageSize, cancellationToken).ConfigureAwait(false);
        return new IncomingLetterPageDto(items.Select(l => ToRow(l, hidden: false)).ToList(), total);
    }

    public async Task<Result<RecipientChoicesDto>> Handle(RecipientChoicesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var directory = await access.DirectoryAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var signers = await people.ListAsync(query.CompanyId, DocumentsPermissions.OutgoingSign, cancellationToken).ConfigureAwait(false);
        return new RecipientChoicesDto(
            directory.Departments.Where(d => d.IsActive).Select(d => new DepartmentChoiceDto(d.Id, d.Code, d.Name, d.NameAmharic,
                directory.People.FirstOrDefault(p => p.Id == d.ManagerId)?.Name, directory.CanReceive(d))).ToList(),
            directory.People.Select(p => new PersonChoiceDto(p.Id, p.Name)).ToList(),
            directory.People.Where(p => signers.Any(s => s.Id == p.Id)).Select(p => new PersonChoiceDto(p.Id, p.Name)).ToList());
    }

    /// <summary>Loads the letter locked, checks it may be opened, makes the change and tells whoever has it now (or the registrar, when it came back).</summary>
    private async Task<Result<IncomingLetterDto>> ChangeAsync(Guid id, Func<IncomingLetter, Actor, Task<Result>> change, string? tell, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var letter = await letters.GetForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
        if (letter is null || await OpenAsync(letter, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Letter", id);
        }

        var before = letter.Movements.Count;
        var changed = await change(letter, actor).ConfigureAwait(false);
        if (changed.IsFailure)
        {
            return changed.Error!;
        }

        letter.ModifiedAt = clock.GetUtcNow();
        letter.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (tell is not null)
        {
            await TellAsync(letter, tell, letter.Movements.Skip(before).Where(m => m.Kind == MovementKind.Copied).Select(m => m.To!).ToList(), actor, cancellationToken).ConfigureAwait(false);
        }

        return ToDto(letter, actor);
    }

    private async Task TellAsync(IncomingLetter letter, string title, IReadOnlyList<Recipient> copies, Actor by, CancellationToken cancellationToken)
    {
        var directory = await access.DirectoryAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false);
        var severity = letter.Urgency == LetterUrgency.Normal && !letter.IsOverdue(Today) ? NotificationSeverity.Info : letter.Urgency != LetterUrgency.VeryUrgent ? NotificationSeverity.Warning : NotificationSeverity.Critical;
        var holders = letter.Holder is { } holder ? directory.Readers(holder) : directory.People.Where(p => p.Id == letter.RegisteredBy).ToList();

        // A confidential letter's subject stays inside the letter.
        var body = letter.Confidential ? "Confidential · ሚስጥራዊ" : $"{letter.SenderName}: {letter.Subject}";
        foreach (var person in holders.Where(p => p.Id != by.UserId))
        {
            await notifier.NotifyUserAsync(letter.CompanyId, person.Username, new NotificationMessage($"{title}: {letter.Number}", body, "IncomingLetter", letter.Id, severity), cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var person in copies.SelectMany(directory.Readers).DistinctBy(p => p.Id).Where(p => p.Id != by.UserId && holders.All(h => h.Id != p.Id)))
        {
            await notifier.NotifyUserAsync(letter.CompanyId, person.Username, new NotificationMessage($"Copy of a letter · የደብዳቤ ግልባጭ: {letter.Number}", body, "IncomingLetter", letter.Id), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<Actor?> OpenAsync(IncomingLetter letter, CancellationToken cancellationToken) =>
        await access.ActorAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false) is { } actor
            && await access.MayOpenAsync(letter, actor, cancellationToken).ConfigureAwait(false) ? actor : null;

    private static RecipientDto? ToDto(Recipient? r) => r is null ? null : new(r.DepartmentId, r.DepartmentName, r.UserId, r.UserName);

    private IncomingLetterRowDto ToRow(IncomingLetter l, bool hidden) => new(l.Id, l.Number, l.ReceivedOn, l.Status.ToString(), l.Confidential, hidden, hidden ? null : l.SenderName,
        hidden ? null : l.SenderReference, hidden ? null : l.Subject, l.Urgency.ToString(), l.ReplyBy, l.IsOverdue(Today), hidden ? null : ToDto(l.Holder));

    private IncomingLetterDto ToDto(IncomingLetter l, Actor by) => new(l.Id, l.CompanyId, l.Number, l.Status.ToString(), l.ReceivedOn, l.SenderName, l.SenderReference, l.LetterDate,
        l.Subject, l.Channel.ToString(), l.Urgency.ToString(), l.Confidential, l.ReplyBy, l.IsOverdue(Today), l.Enclosures, l.Notes, ToDto(l.Holder),
        l.Movements.Select(m => new MovementDto(m.At, m.Kind.ToString(), m.By, ToDto(m.To), m.Note)).ToList(),
        new LetterActionsDto(l.CanCorrect(by), l.CanDispatch(by), l.CanAccept(by), l.CanForward(by), l.CanForward(by), l.CanClose(by), l.CanReopen(by), l.CanCancel(by), l.CanRemind(by, Today, clock.GetUtcNow())));
}

/// <summary>The departments of a company and the people who can open letters.</summary>
internal sealed record LetterDirectory(IReadOnlyList<DepartmentInfo> Departments, IReadOnlyList<CompanyUser> People)
{
    /// <summary>Someone who leads it can open letters.</summary>
    public bool CanReceive(DepartmentInfo department) => People.Any(p => department.IsLedBy(p.Id));

    public Result<Recipient> Find(RecipientInput? input)
    {
        if (input?.DepartmentId is { } departmentId && input.UserId is null)
        {
            return Departments.FirstOrDefault(d => d.Id == departmentId && d.IsActive) is not { } department ? Error.NotFound("Department", departmentId)
                : CanReceive(department) ? new Recipient(department.Id, department.Name, null, null)
                : Error.Validation($"{department.Name} has no manager who can open letters. Name one under Settings, Departments, or send the letter to a person.");
        }

        if (input?.UserId is { } userId && input.DepartmentId is null)
        {
            return People.FirstOrDefault(p => p.Id == userId) is { } person ? new Recipient(null, null, person.Id, person.Name) : Error.Validation("This person cannot open letters in this company.");
        }

        return Error.Validation("Send the letter to a department or to a person.");
    }

    public IReadOnlyList<CompanyUser> Readers(Recipient to) => to.UserId is { } user ? People.Where(p => p.Id == user).ToList()
        : People.Where(p => Departments.Any(d => d.Id == to.DepartmentId && d.IsLedBy(p.Id))).ToList();
}
