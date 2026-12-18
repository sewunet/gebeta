using Gebeta.SharedKernel;

namespace Gebeta.Documents.Domain;

/// <summary>Where a letter is: with the office, on its way to someone, with that person, or finished.</summary>
public enum LetterStatus
{
    Registered,
    Dispatched,
    Accepted,
    Closed,
    Cancelled,
}

public enum LetterChannel
{
    Hand,
    Post,
    Courier,
    Email,
    Fax,
}

public enum LetterUrgency
{
    Normal,
    Urgent,
    VeryUrgent,
}

public enum MovementKind
{
    Registered,
    Dispatched,
    Copied,
    Accepted,
    Forwarded,
    Returned,
    Closed,
    Reopened,
    Cancelled,

    // Of letters the company writes (OutgoingLetter); new kinds go at the end.
    Drafted,
    Submitted,
    Reviewed,
    Approved,
    SentBack,
    TakenBack,
    Numbered,
    Delivered,
    SignatureGiven,
    Finalised,
    Reminded,
}

/// <summary>A department, or a person. The names are kept as they were then.</summary>
public sealed record Recipient(Guid? DepartmentId, string? DepartmentName, Guid? UserId, string? UserName)
{
    public bool SameAs(Recipient? other) => other is not null && (DepartmentId, UserId) == (other.DepartmentId, other.UserId);
}

public sealed record LetterMovement(DateTimeOffset At, MovementKind Kind, string By, Recipient? To = null, string? Note = null);

/// <summary>Who is acting: the user, the departments they lead as manager or deputy, and whether they work for the Documentation Office.</summary>
public sealed record Actor(Guid UserId, string Name, IReadOnlyCollection<Guid> Departments, bool IsOffice);

/// <summary>What the office writes down about a letter that arrived.</summary>
public sealed record LetterDetails(string SenderName, string? SenderReference, DateOnly? LetterDate, string Subject, DateOnly ReceivedOn, LetterChannel Channel, LetterUrgency Urgency,
    bool Confidential, DateOnly? ReplyBy, int Enclosures, string? Notes);

/// <summary>
/// A letter that came from outside (docs/modules/documents.md). The office registers it, which gives it the next number, and dispatches it to a
/// department or a person. Whoever has it accepts it and then closes it with what was done, sends it on, or returns it to the office. Every step stays
/// on record. A number is never given again: a letter registered by mistake is cancelled and keeps its number.
/// </summary>
public sealed class IncomingLetter : Entity, IAudited
{
    private readonly List<LetterMovement> _movements = [];
    private readonly List<Guid> _sentToUsers = [];
    private readonly List<Guid> _sentToDepartments = [];

    private IncomingLetter()
    {
        Number = string.Empty;
        SenderName = string.Empty;
        Subject = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Number { get; private set; }
    public LetterStatus Status { get; private set; }
    public string SenderName { get; private set; }
    public string? SenderReference { get; private set; }

    /// <summary>The date written on the letter.</summary>
    public DateOnly? LetterDate { get; private set; }

    public string Subject { get; private set; }
    public DateOnly ReceivedOn { get; private set; }
    public LetterChannel Channel { get; private set; }
    public LetterUrgency Urgency { get; private set; }

    /// <summary>Only whoever registered it, those it was sent to and holders of a special permission may open it.</summary>
    public bool Confidential { get; private set; }

    public DateOnly? ReplyBy { get; private set; }
    public int Enclosures { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>The user who registered it.</summary>
    public Guid RegisteredBy { get; private set; }

    /// <summary>Who has it now: a department until someone there accepts it, then that person. Both null while the office has it.</summary>
    public Guid? HolderDepartmentId { get; private set; }
    public string? HolderDepartmentName { get; private set; }
    public Guid? HolderUserId { get; private set; }
    public string? HolderUserName { get; private set; }

    public IReadOnlyList<LetterMovement> Movements => _movements;

    /// <summary>Everyone it was ever sent or copied to; they may go on reading it.</summary>
    public IReadOnlyList<Guid> SentToUsers => _sentToUsers;
    public IReadOnlyList<Guid> SentToDepartments => _sentToDepartments;

    public Recipient? Holder => HolderDepartmentId is null && HolderUserId is null ? null : new(HolderDepartmentId, HolderDepartmentName, HolderUserId, HolderUserName);

    public bool IsOpen => Status is LetterStatus.Registered or LetterStatus.Dispatched or LetterStatus.Accepted;

    public bool IsOverdue(DateOnly today) => IsOpen && ReplyBy < today;

    public static Result<IncomingLetter> Register(Guid companyId, LetterDetails details, Actor by, DateOnly today, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(by);
        var letter = new IncomingLetter { CompanyId = companyId, RegisteredBy = by.UserId };
        var set = letter.Set(details, today);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        letter._movements.Add(new LetterMovement(at, MovementKind.Registered, by.Name));
        return letter;
    }

    /// <summary>Given once, in the transaction that saves the letter.</summary>
    public void AssignNumber(string number)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        if (Number.Length > 0)
        {
            throw new DomainException("documents.letter_numbered", $"The letter already has number {Number}.");
        }

        Number = number;
    }

    public bool CanCorrect(Actor by) => by.IsOffice && IsOpen;

    public bool CanDispatch(Actor by) => by.IsOffice && (Status is LetterStatus.Registered or LetterStatus.Dispatched);

    public bool CanAccept(Actor by) => Status == LetterStatus.Dispatched && IsWith(by);

    public bool CanForward(Actor by) => (Status is LetterStatus.Dispatched or LetterStatus.Accepted) && IsWith(by);

    /// <summary>Whoever accepted it says what was done; the office may file a letter that needs nobody.</summary>
    public bool CanClose(Actor by) => (Status == LetterStatus.Accepted && IsWith(by)) || (Status == LetterStatus.Registered && by.IsOffice);

    /// <summary>Someone has an overdue letter (one the office still has needs no reminder) and was not reminded of it in the last 12 hours.</summary>
    public bool CanRemind(Actor by, DateOnly today, DateTimeOffset at) => MayRemind(by, today) && !WasJustReminded(at);

    private bool MayRemind(Actor by, DateOnly today) => by.IsOffice && IsOverdue(today) && Holder is not null;

    /// <summary>The same holder: whoever it was sent on to since has not been told.</summary>
    private bool WasJustReminded(DateTimeOffset at) => _movements.LastOrDefault(m => m.Kind == MovementKind.Reminded) is { } last && at - last.At < TimeSpan.FromHours(12) && Holder!.SameAs(last.To);

    public bool CanReopen(Actor by) => by.IsOffice && Status == LetterStatus.Closed;

    public bool CanCancel(Actor by) => by.IsOffice && Status == LetterStatus.Registered;

    /// <summary>The person it is with, or a leader of the department it is with while nobody there has accepted it.</summary>
    public bool IsWith(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return HolderUserId is { } user ? user == by.UserId : HolderDepartmentId is { } department && by.Departments.Contains(department);
    }

    /// <summary>It was sent or copied to them, or to a department they lead, or they registered it.</summary>
    public bool WasSentTo(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return RegisteredBy == by.UserId || _sentToUsers.Contains(by.UserId) || _sentToDepartments.Any(by.Departments.Contains);
    }

    public Result Correct(LetterDetails details, Actor by, DateOnly today) =>
        CanCorrect(by) ? Set(details, today) : Refused("Only the Documentation Office may correct a letter, and only until it is closed.");

    /// <summary>The office sends it out. Until it is accepted the office may send it elsewhere, when it went to the wrong place.</summary>
    /// <param name="replyBy">The reply-by date from now on; null when none is needed, also when there was one.</param>
    public Result Dispatch(Recipient to, IReadOnlyCollection<Recipient> copies, DateOnly? replyBy, string? note, Actor by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(copies);
        if (!CanDispatch(by))
        {
            return Refused(Status == LetterStatus.Accepted ? $"{HolderUserName} has accepted the letter; they can return it or send it on." : "This letter cannot be dispatched.");
        }

        if (replyBy < ReceivedOn)
        {
            return Result.Failure(Error.Validation("The reply cannot be due before the letter arrived."));
        }

        if (Send(MovementKind.Dispatched, to, note, by, at) is { IsFailure: true } refused)
        {
            return refused;
        }

        ReplyBy = replyBy;
        foreach (var copy in copies.Where(c => !c.SameAs(to)).DistinctBy(c => (c.DepartmentId, c.UserId)))
        {
            Remember(copy);
            _movements.Add(new LetterMovement(at, MovementKind.Copied, by.Name, copy));
        }

        return Result.Success();
    }

    public DateTimeOffset? LastRemindedAt => _movements.LastOrDefault(m => m.Kind == MovementKind.Reminded)?.At;

    /// <summary>The office reminds whoever has an overdue letter, at most once in 12 hours for the same holder.</summary>
    public Result Remind(Actor by, DateOnly today, DateTimeOffset at)
    {
        if (!MayRemind(by, today))
        {
            return Result.Failure(Error.Conflict("The office reminds whoever has an overdue letter."));
        }

        if (WasJustReminded(at))
        {
            return Result.Failure(Error.Conflict("They were reminded of this letter less than 12 hours ago."));
        }

        _movements.Add(new LetterMovement(at, MovementKind.Reminded, by.Name, Holder));
        return Result.Success();
    }

    public Result Accept(Actor by, DateTimeOffset at)
    {
        if (!CanAccept(by))
        {
            return Refused("Only whoever the letter was sent to can accept it, once.");
        }

        (HolderUserId, HolderUserName, Status) = (by.UserId, by.Name, LetterStatus.Accepted);
        Remember(new Recipient(null, null, by.UserId, by.Name));
        _movements.Add(new LetterMovement(at, MovementKind.Accepted, by.Name));
        return Result.Success();
    }

    public Result Forward(Recipient to, string? note, Actor by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(to);
        if (!CanForward(by))
        {
            return Refused("Only whoever has the letter can send it on.");
        }

        return to.UserId == by.UserId ? Result.Failure(Error.Validation("The letter is already with you.")) : Send(MovementKind.Forwarded, to, note, by, at);
    }

    public Result Return(string reason, Actor by, DateTimeOffset at)
    {
        if (!CanForward(by))
        {
            return Refused("Only whoever has the letter can return it.");
        }

        return Step(MovementKind.Returned, LetterStatus.Registered, reason, "Say why the letter goes back to the office.", by, at, withOffice: true);
    }

    public Result Close(string outcome, Actor by, DateTimeOffset at) => CanClose(by)
        ? Step(MovementKind.Closed, LetterStatus.Closed, outcome, "Say what was done with the letter.", by, at)
        : Refused("Accept the letter first; then whoever has it can close it.");

    public Result Reopen(string reason, Actor by, DateTimeOffset at) => CanReopen(by)
        ? Step(MovementKind.Reopened, HolderUserId is null ? LetterStatus.Registered : LetterStatus.Accepted, reason, "Say why the letter is opened again.", by, at)
        : Refused("Only the Documentation Office may open a closed letter again.");

    public Result Cancel(string reason, Actor by, DateTimeOffset at) => CanCancel(by)
        ? Step(MovementKind.Cancelled, LetterStatus.Cancelled, reason, "Say why the letter is cancelled.", by, at)
        : Refused("Only a letter that is with the office can be cancelled.");

    private Result Send(MovementKind kind, Recipient to, string? note, Actor by, DateTimeOffset at)
    {
        if ((to.DepartmentId is null) == (to.UserId is null))
        {
            return Result.Failure(Error.Validation("Send the letter to a department or to a person."));
        }

        if (to.SameAs(Holder))
        {
            return Result.Failure(Error.Validation("The letter is already there."));
        }

        if (note?.Trim().Length > 1000)
        {
            return Result.Failure(Error.Validation("A note is at most 1,000 characters."));
        }

        (HolderDepartmentId, HolderDepartmentName, HolderUserId, HolderUserName) = to;
        Status = LetterStatus.Dispatched;
        Remember(to);
        _movements.Add(new LetterMovement(at, kind, by.Name, to, Clean(note)));
        return Result.Success();
    }

    private Result Step(MovementKind kind, LetterStatus status, string note, string question, Actor by, DateTimeOffset at, bool withOffice = false)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 1000)
        {
            return Result.Failure(Error.Validation($"{question} (At most 1,000 characters.)"));
        }

        if (withOffice)
        {
            (HolderDepartmentId, HolderDepartmentName, HolderUserId, HolderUserName) = (null, null, null, null);
        }

        Status = status;
        _movements.Add(new LetterMovement(at, kind, by.Name, null, note.Trim()));
        return Result.Success();
    }

    private void Remember(Recipient to)
    {
        if (to.UserId is { } user && !_sentToUsers.Contains(user))
        {
            _sentToUsers.Add(user);
        }

        if (to.DepartmentId is { } department && !_sentToDepartments.Contains(department))
        {
            _sentToDepartments.Add(department);
        }
    }

    private Result Set(LetterDetails d, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(d);
        var error =
            string.IsNullOrWhiteSpace(d.SenderName) || d.SenderName.Trim().Length > 200 ? "Say who sent the letter (at most 200 characters)."
            : string.IsNullOrWhiteSpace(d.Subject) || d.Subject.Trim().Length > 300 ? "Write the subject of the letter (at most 300 characters)."
            : d.SenderReference?.Trim().Length > 80 ? "The sender's reference is at most 80 characters."
            : d.Notes?.Trim().Length > 2000 ? "Notes are at most 2,000 characters."
            : d.ReceivedOn > today ? "A letter cannot have arrived after today."
            : d.LetterDate > d.ReceivedOn ? "The letter cannot be dated after it arrived."
            : d.ReplyBy < d.ReceivedOn ? "The reply cannot be due before the letter arrived."
            : d.Enclosures is < 0 or > 999 ? "The number of enclosures is 0 to 999."
            : !Enum.IsDefined(d.Channel) || !Enum.IsDefined(d.Urgency) ? "Choose how the letter arrived and how urgent it is."
            : null;
        if (error is not null)
        {
            return Result.Failure(Error.Validation(error));
        }

        (SenderName, SenderReference, LetterDate, Subject, ReceivedOn) = (d.SenderName.Trim(), Clean(d.SenderReference), d.LetterDate, d.Subject.Trim(), d.ReceivedOn);
        (Channel, Urgency, Confidential, ReplyBy, Enclosures, Notes) = (d.Channel, d.Urgency, d.Confidential, d.ReplyBy, d.Enclosures, Clean(d.Notes));
        return Result.Success();
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Result Refused(string why) => Result.Failure(Error.Conflict(why));
}
