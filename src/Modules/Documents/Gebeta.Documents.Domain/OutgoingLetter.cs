using Gebeta.SharedKernel;

namespace Gebeta.Documents.Domain;

/// <summary>A letter leaves the company; a memo stays inside and goes to departments or people.</summary>
public enum OutgoingKind
{
    Letter,
    Memo,
}

public enum LetterLanguage
{
    Amharic,
    English,
}

/// <summary>Written, going round for approval, approved by its signer, numbered by the office, and sent.</summary>
public enum OutgoingStatus
{
    Draft,
    InApproval,
    Approved,
    Numbered,
    Dispatched,
    Cancelled,
}

public sealed record Person(Guid Id, string Name);

/// <summary>What the writer fills in. <paramref name="From"/> is the department it comes from; <paramref name="To"/> is for a memo, the name and address for a letter.</summary>
public sealed record OutgoingDetails(OutgoingKind Kind, LetterLanguage Language, Recipient? From, string? ToName, string? ToAddress, IReadOnlyList<Recipient> To,
    IReadOnlyList<Recipient> Copies, string? OutsideCopies, string Subject, string Body, LetterUrgency Urgency, bool Confidential, int Enclosures, IReadOnlyList<Person> Reviewers,
    Person Signer, string? SignerTitle);

/// <summary>
/// A letter or memo the company writes (docs/modules/documents.md). Its writer sends it to the reviewers, one after the other, and last to the signer; any of
/// them may send it back. Once the signer approves, its text is fixed and the office gives it the next number, has it signed and stamped, and dispatches it.
/// A number is never given again: a numbered letter that does not go out is cancelled and keeps its number.
/// </summary>
public sealed class OutgoingLetter : Entity, IAudited
{
    private readonly List<Recipient> _to = [];
    private readonly List<Recipient> _copies = [];
    private readonly List<Person> _reviewers = [];
    private readonly List<LetterMovement> _movements = [];
    private readonly List<Guid> _shownTo = [];
    private readonly List<Guid> _sentToUsers = [];
    private readonly List<Guid> _sentToDepartments = [];

    private OutgoingLetter()
    {
        Subject = string.Empty;
        Body = string.Empty;
        WrittenByName = string.Empty;
        SignerName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public OutgoingKind Kind { get; private set; }
    public LetterLanguage Language { get; private set; }
    public OutgoingStatus Status { get; private set; }

    /// <summary>Null until the office numbers it.</summary>
    public string? Number { get; private set; }

    /// <summary>The date on the letter: the day it was numbered.</summary>
    public DateOnly? LetterDate { get; private set; }

    public Guid? FromDepartmentId { get; private set; }
    public string? FromDepartmentName { get; private set; }
    public string? ToName { get; private set; }
    public string? ToAddress { get; private set; }
    public IReadOnlyList<Recipient> To => _to;
    public IReadOnlyList<Recipient> Copies => _copies;

    /// <summary>Offices outside that get a copy, one a line, printed under the letter.</summary>
    public string? OutsideCopies { get; private set; }

    public string Subject { get; private set; }
    public string Body { get; private set; }
    public LetterUrgency Urgency { get; private set; }
    public bool Confidential { get; private set; }
    public int Enclosures { get; private set; }

    /// <summary>The incoming letter it answers.</summary>
    public Guid? InReplyToId { get; private set; }
    public string? InReplyToNumber { get; private set; }

    public Guid WrittenBy { get; private set; }
    public string WrittenByName { get; private set; }
    public IReadOnlyList<Person> Reviewers => _reviewers;
    public Guid SignerId { get; private set; }
    public string SignerName { get; private set; }

    /// <summary>The position written under the signer's name.</summary>
    public string? SignerTitle { get; private set; }

    /// <summary>Whose approval it waits for; null when it is not going round.</summary>
    public Guid? WaitingForId { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>The signer put their signature on it when they approved; null when it is signed on paper.</summary>
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>The picture of the signature as it was then.</summary>
    public Guid? SignatureFileId { get; private set; }

    public Guid? StampId { get; private set; }
    public string? StampName { get; private set; }

    /// <summary>The final PDF in the files database: made once, with the number, signature and stamp, and never changed.</summary>
    public Guid? PdfFileId { get; private set; }
    public string? PdfSha256 { get; private set; }

    /// <summary>In the QR code on the letter: whoever holds the letter can ask whether the company sent it. Given with the number; it cannot be guessed.</summary>
    public string? CheckCode { get; private set; }
    public LetterChannel? Channel { get; private set; }
    public DateOnly? SentOn { get; private set; }
    public DateOnly? DeliveredOn { get; private set; }
    public string? ReceivedBy { get; private set; }

    public IReadOnlyList<LetterMovement> Movements => _movements;

    /// <summary>Reviewers and signers it has reached; they may go on reading it.</summary>
    public IReadOnlyList<Guid> ShownTo => _shownTo;

    /// <summary>Who received it or a copy inside the company.</summary>
    public IReadOnlyList<Guid> SentToUsers => _sentToUsers;
    public IReadOnlyList<Guid> SentToDepartments => _sentToDepartments;

    /// <summary>The office sees it from the signer's approval on; a numbered one always.</summary>
    public bool IsInRegister => Number is not null || Status == OutgoingStatus.Approved;

    public string? WaitingForName => WaitingForId is not { } id ? null : _reviewers.FirstOrDefault(r => r.Id == id)?.Name ?? SignerName;

    public bool WaitsForSigner => WaitingForId is { } id && id == SignerId;

    public static Result<OutgoingLetter> Write(Guid companyId, OutgoingDetails details, IncomingLetter? answers, Actor by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(by);
        var letter = new OutgoingLetter
        {
            CompanyId = companyId, WrittenBy = by.UserId, WrittenByName = by.Name, InReplyToId = answers?.Id, InReplyToNumber = answers?.Number,
        };
        var set = letter.Set(details);
        if (set.IsFailure)
        {
            return set.Error!;
        }

        // What it answers would show in it.
        if (answers is { Confidential: true } && !letter.Confidential)
        {
            return Error.Validation("The letter it answers is confidential, so this one must be confidential too.");
        }

        letter._movements.Add(new LetterMovement(at, MovementKind.Drafted, by.Name));
        return letter;
    }

    public bool CanCorrect(Actor by) => Status == OutgoingStatus.Draft && IsWriter(by);

    public bool CanTakeBack(Actor by) => Status == OutgoingStatus.InApproval && IsWriter(by);

    public bool CanApprove(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return Status == OutgoingStatus.InApproval && WaitingForId == by.UserId;
    }

    /// <summary>Whoever it waits for; the office too, while it has no number.</summary>
    public bool CanSendBack(Actor by) => CanApprove(by) || (Status == OutgoingStatus.Approved && by.IsOffice);

    public bool CanNumber(Actor by) => Status == OutgoingStatus.Approved && Office(by);

    /// <summary>The office makes the final PDF of a letter that was signed here.</summary>
    public bool CanFinalise(Actor by) => Status == OutgoingStatus.Numbered && SignedAt is not null && PdfFileId is null && Office(by);

    public bool CanDispatch(Actor by) => Status == OutgoingStatus.Numbered && Office(by);

    public bool CanRecordDelivery(Actor by) => Status == OutgoingStatus.Dispatched && Kind == OutgoingKind.Letter && DeliveredOn is null && Office(by);

    public bool CanCancel(Actor by) => CanCorrect(by) || ((Status is OutgoingStatus.Approved or OutgoingStatus.Numbered) && Office(by));

    /// <summary>They wrote it, it came to them for approval, or it was sent or copied to them or to a department they lead.</summary>
    public bool IsKnownTo(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return IsWriter(by) || _shownTo.Contains(by.UserId) || _sentToUsers.Contains(by.UserId) || _sentToDepartments.Any(by.Departments.Contains);
    }

    /// <param name="answersConfidential">The letter it answers is confidential.</param>
    public Result Correct(OutgoingDetails details, bool answersConfidential, Actor by)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (!CanCorrect(by))
        {
            return Refused("Only its writer may change a letter, and only while it is a draft.");
        }

        return answersConfidential && !details.Confidential
            ? Result.Failure(Error.Validation("The letter it answers is confidential, so this one must be confidential too."))
            : Set(details);
    }

    public Result Submit(Actor by, DateTimeOffset at)
    {
        if (!CanCorrect(by))
        {
            return Refused("Only its writer may send a draft for approval.");
        }

        Status = OutgoingStatus.InApproval;
        WaitFor(_reviewers.Count > 0 ? _reviewers[0] : new Person(SignerId, SignerName), MovementKind.Submitted, null, by, at);
        return Result.Success();
    }

    public Result TakeBack(Actor by, DateTimeOffset at)
    {
        if (!CanTakeBack(by))
        {
            return Refused("Only its writer may take a letter back, and only until the signer approves it.");
        }

        return BackToDraft(MovementKind.TakenBack, null, by, at);
    }

    /// <summary>The next reviewer gets it; after the last one the signer; after the signer the office.</summary>
    /// <param name="signature">The signer's signature, when they sign here and not on paper.</param>
    public Result Approve(string? note, Actor by, DateTimeOffset at, Guid? signature = null)
    {
        if (!CanApprove(by))
        {
            return Refused("The letter is not waiting for your approval.");
        }

        if (TooLong(note))
        {
            return Result.Failure(Error.Validation("A note is at most 1,000 characters."));
        }

        if (!WaitsForSigner)
        {
            if (signature is not null)
            {
                return Result.Failure(Error.Validation("Only the signer signs the letter."));
            }

            var next = _reviewers.FindIndex(r => r.Id == by.UserId) + 1;
            WaitFor(next < _reviewers.Count ? _reviewers[next] : new Person(SignerId, SignerName), MovementKind.Reviewed, note, by, at);
            return Result.Success();
        }

        (Status, WaitingForId, ApprovedAt) = (OutgoingStatus.Approved, null, at);
        (SignatureFileId, SignedAt) = (signature, signature is null ? null : at);
        _movements.Add(new LetterMovement(at, signature is null ? MovementKind.Approved : MovementKind.SignatureGiven, by.Name, null, Clean(note)));
        return Result.Success();
    }

    public Result SendBack(string reason, Actor by, DateTimeOffset at)
    {
        if (!CanSendBack(by))
        {
            return Refused("The letter is not waiting for you.");
        }

        return string.IsNullOrWhiteSpace(reason) || TooLong(reason)
            ? Result.Failure(Error.Validation("Say what has to change. (At most 1,000 characters.)"))
            : BackToDraft(MovementKind.SentBack, reason, by, at);
    }

    /// <summary>Given once, after the signer approved, in the transaction that saves the letter.</summary>
    public Result AssignNumber(string number, string checkCode, DateOnly date, Actor by, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(checkCode);
        if (!CanNumber(by))
        {
            return Refused("The office gives a letter its number once, after its signer has approved it.");
        }

        (Number, CheckCode, LetterDate, Status) = (number, checkCode, date, OutgoingStatus.Numbered);
        _movements.Add(new LetterMovement(at, MovementKind.Numbered, by.Name, null, number));
        return Result.Success();
    }

    /// <summary>Keeps the final PDF. Without a stamp when the company stamps on paper, or for a memo.</summary>
    public Result Finalise(Guid pdfFileId, string sha256, Stamp? stamp, Actor by, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        if (!CanFinalise(by))
        {
            return Refused("The office makes the final PDF once, of a letter that its signer signed here and that has a number.");
        }

        (PdfFileId, PdfSha256, StampId, StampName) = (pdfFileId, sha256, stamp?.Id, stamp?.Name);
        _movements.Add(new LetterMovement(at, MovementKind.Finalised, by.Name, null, stamp?.Name));
        return Result.Success();
    }

    /// <summary>A letter goes out by post, hand and so on; a memo and the copies inside the company reach their readers here.</summary>
    /// <param name="onPaper">The office has the letter signed and stamped on paper, so far as that was not done here.</param>
    public Result Dispatch(LetterChannel? channel, bool onPaper, string? note, DateOnly today, Actor by, DateTimeOffset at)
    {
        if (!CanDispatch(by))
        {
            return Refused("The office dispatches a letter once it has a number.");
        }

        if (Kind == OutgoingKind.Letter && (channel is not { } how || !Enum.IsDefined(how)))
        {
            return Result.Failure(Error.Validation("Choose how the letter is sent."));
        }

        if (Kind == OutgoingKind.Letter && StampId is null && !onPaper)
        {
            return Result.Failure(Error.Validation("Stamp the letter first, or confirm that it was signed and stamped on paper."));
        }

        if (TooLong(note))
        {
            return Result.Failure(Error.Validation("A note is at most 1,000 characters."));
        }

        (Status, SentOn, Channel) = (OutgoingStatus.Dispatched, today, Kind == OutgoingKind.Letter ? channel : null);
        if (Kind == OutgoingKind.Letter)
        {
            _movements.Add(new LetterMovement(at, MovementKind.Dispatched, by.Name, null, Clean(note)));
        }

        foreach (var to in _to)
        {
            Reach(to);
            _movements.Add(new LetterMovement(at, MovementKind.Dispatched, by.Name, to, Clean(note)));
        }

        foreach (var copy in _copies)
        {
            Reach(copy);
            _movements.Add(new LetterMovement(at, MovementKind.Copied, by.Name, copy));
        }

        return Result.Success();
    }

    /// <summary>Who signed for it at the other end, from the delivery book or the courier's slip.</summary>
    public Result RecordDelivery(string receivedBy, DateOnly on, DateOnly today, Actor by, DateTimeOffset at)
    {
        if (!CanRecordDelivery(by))
        {
            return Refused("Delivery is recorded once, for a letter that was dispatched.");
        }

        if (string.IsNullOrWhiteSpace(receivedBy) || receivedBy.Trim().Length > 140)
        {
            return Result.Failure(Error.Validation("Say who received the letter (at most 140 characters)."));
        }

        if (on < SentOn || on > today)
        {
            return Result.Failure(Error.Validation("The delivery is between the day it was sent and today."));
        }

        (ReceivedBy, DeliveredOn) = (receivedBy.Trim(), on);
        _movements.Add(new LetterMovement(at, MovementKind.Delivered, by.Name, null, ReceivedBy));
        return Result.Success();
    }

    public Result Cancel(string reason, Actor by, DateTimeOffset at)
    {
        if (!CanCancel(by))
        {
            return Refused("Its writer may cancel a draft; the office may cancel a letter that has not been dispatched.");
        }

        if (string.IsNullOrWhiteSpace(reason) || TooLong(reason))
        {
            return Result.Failure(Error.Validation("Say why the letter is cancelled. (At most 1,000 characters.)"));
        }

        Status = OutgoingStatus.Cancelled;
        _movements.Add(new LetterMovement(at, MovementKind.Cancelled, by.Name, null, reason.Trim()));
        return Result.Success();
    }

    private bool IsWriter(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return WrittenBy == by.UserId;
    }

    private static bool Office(Actor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        return by.IsOffice;
    }

    private void WaitFor(Person next, MovementKind kind, string? note, Actor by, DateTimeOffset at)
    {
        WaitingForId = next.Id;
        if (!_shownTo.Contains(next.Id))
        {
            _shownTo.Add(next.Id);
        }

        _movements.Add(new LetterMovement(at, kind, by.Name, new Recipient(null, null, next.Id, next.Name), Clean(note)));
    }

    private Result BackToDraft(MovementKind kind, string? note, Actor by, DateTimeOffset at)
    {
        (Status, WaitingForId, ApprovedAt, SignedAt, SignatureFileId) = (OutgoingStatus.Draft, null, null, null, null);
        _movements.Add(new LetterMovement(at, kind, by.Name, null, Clean(note)));
        return Result.Success();
    }

    private void Reach(Recipient to)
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

    private Result Set(OutgoingDetails d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var memo = d.Kind == OutgoingKind.Memo;
        var error =
            !Enum.IsDefined(d.Kind) || !Enum.IsDefined(d.Language) || !Enum.IsDefined(d.Urgency) ? "Choose the kind of letter, its language and how urgent it is."
            : !memo && (string.IsNullOrWhiteSpace(d.ToName) || d.ToName.Trim().Length > 200) ? "Say who the letter is to (at most 200 characters)."
            : !memo && d.ToAddress?.Trim().Length > 500 ? "The address is at most 500 characters."
            : memo && d.To.Count == 0 ? "Choose the departments or people the memo goes to."
            : d.To.Count + d.Copies.Count > 100 ? "A letter goes to at most 100 departments and people."
            : d.OutsideCopies?.Trim().Length > 1000 ? "The copies outside are at most 1,000 characters."
            : string.IsNullOrWhiteSpace(d.Subject) || d.Subject.Trim().Length > 300 ? "Write the subject of the letter (at most 300 characters)."
            : string.IsNullOrWhiteSpace(d.Body) || d.Body.Trim().Length > 20_000 ? "Write the letter (at most 20,000 characters)."
            : d.Enclosures is < 0 or > 999 ? "The number of enclosures is 0 to 999."
            : d.SignerTitle?.Trim().Length > 140 ? "The signer's position is at most 140 characters."
            : d.Reviewers.Count > 10 ? "A letter has at most 10 reviewers."
            : d.Reviewers.DistinctBy(r => r.Id).Count() != d.Reviewers.Count ? "Each reviewer is named once."
            : d.Reviewers.Any(r => r.Id == WrittenBy || r.Id == d.Signer.Id) ? "A reviewer is someone other than the writer and the signer."
            : null;
        if (error is not null)
        {
            return Result.Failure(Error.Validation(error));
        }

        (Kind, Language, Subject, Body) = (d.Kind, d.Language, d.Subject.Trim(), d.Body.Trim().ReplaceLineEndings("\n"));
        (FromDepartmentId, FromDepartmentName) = (d.From?.DepartmentId, d.From?.DepartmentName);
        (ToName, ToAddress, OutsideCopies) = memo ? (null, null, null) : (d.ToName!.Trim(), Clean(d.ToAddress), Clean(d.OutsideCopies));
        (Urgency, Confidential, Enclosures) = (d.Urgency, d.Confidential, d.Enclosures);
        (SignerId, SignerName, SignerTitle) = (d.Signer.Id, d.Signer.Name, Clean(d.SignerTitle));
        Fill(_to, memo ? d.To.DistinctBy(r => (r.DepartmentId, r.UserId)) : []);
        Fill(_copies, d.Copies.DistinctBy(r => (r.DepartmentId, r.UserId)).Where(c => !_to.Any(c.SameAs)));
        Fill(_reviewers, d.Reviewers);
        return Result.Success();
    }

    private static void Fill<T>(List<T> list, IEnumerable<T> items)
    {
        var now = items.ToList();
        list.Clear();
        list.AddRange(now);
    }

    private static bool TooLong(string? note) => note?.Trim().Length > 1000;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Result Refused(string why) => Result.Failure(Error.Conflict(why));
}
