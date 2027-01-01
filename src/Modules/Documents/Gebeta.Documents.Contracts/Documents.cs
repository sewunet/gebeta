namespace Gebeta.Documents.Contracts;

public static class DocumentsPermissions
{
    /// <summary>Work on letters sent to oneself or to a department one leads. Whoever has it can be sent letters.</summary>
    public const string LettersWork = "documents.letters.work";

    /// <summary>See the whole register of incoming letters. A confidential letter shows only its number, date and status.</summary>
    public const string IncomingRead = "documents.incoming.read";

    /// <summary>The Documentation Office: register, correct, dispatch, cancel and reopen incoming letters.</summary>
    public const string IncomingCreate = "documents.incoming.create";
    public const string IncomingEdit = "documents.incoming.edit";
    public const string IncomingCancel = "documents.incoming.cancel";

    /// <summary>Open confidential letters one did not register and was not sent; for the head of the office.</summary>
    public const string Confidential = "documents.confidential.read";

    /// <summary>See the register of outgoing letters and memos, from their signer's approval on. Writing one needs only <see cref="LettersWork"/>.</summary>
    public const string OutgoingRead = "documents.outgoing.read";

    /// <summary>The Documentation Office: number, dispatch and cancel outgoing letters, and record their delivery.</summary>
    public const string OutgoingEdit = "documents.outgoing.edit";

    /// <summary>Be chosen as the signer of letters, and approve them as such.</summary>
    public const string OutgoingSign = "documents.outgoing.sign";

    /// <summary>Keep the company's stamps. Using one is the office's (<see cref="OutgoingEdit"/>).</summary>
    public const string StampsCreate = "documents.stamps.create";
    public const string StampsEdit = "documents.stamps.edit";
}

/// <summary>A department or a person a letter goes to. A department's letter reaches its manager and deputy.</summary>
public sealed record RecipientDto(Guid? DepartmentId, string? DepartmentName, Guid? UserId, string? UserName);

/// <summary>One thing that happened to a letter, in order; Kind is a MovementKind.</summary>
public sealed record MovementDto(DateTimeOffset At, string Kind, string By, RecipientDto? To, string? Note);

/// <summary>What the current user may do with a letter now.</summary>
public sealed record LetterActionsDto(bool Correct, bool Dispatch, bool Accept, bool Forward, bool Return, bool Close, bool Reopen, bool Cancel, bool Remind);

/// <summary>A line of the register. For a confidential letter hidden from the reader, Hidden is true and what it says is left out.</summary>
public sealed record IncomingLetterRowDto(Guid Id, string Number, DateOnly ReceivedOn, string Status, bool Confidential, bool Hidden, string? SenderName, string? SenderReference,
    string? Subject, string Urgency, DateOnly? ReplyBy, bool IsOverdue, RecipientDto? Holder);

public sealed record IncomingLetterPageDto(IReadOnlyList<IncomingLetterRowDto> Items, int Total);

public sealed record IncomingLetterDto(Guid Id, Guid CompanyId, string Number, string Status, DateOnly ReceivedOn, string SenderName, string? SenderReference, DateOnly? LetterDate,
    string Subject, string Channel, string Urgency, bool Confidential, DateOnly? ReplyBy, bool IsOverdue, int Enclosures, string? Notes, RecipientDto? Holder,
    IReadOnlyList<MovementDto> Movements, LetterActionsDto Actions);

/// <summary>A department in the list to send to. CanReceive is false while it has no manager who can open letters.</summary>
public sealed record DepartmentChoiceDto(Guid Id, string Code, string Name, string? NameAmharic, string? ManagerName, bool CanReceive);

public sealed record PersonChoiceDto(Guid Id, string Name);

public sealed record RecipientChoicesDto(IReadOnlyList<DepartmentChoiceDto> Departments, IReadOnlyList<PersonChoiceDto> People, IReadOnlyList<PersonChoiceDto> Signers);

/// <summary>A line of the outgoing register or of the user's own letters. Number and date are null until the office numbers it. Hidden as for incoming letters.</summary>
public sealed record OutgoingLetterRowDto(Guid Id, string Kind, string? Number, DateOnly? LetterDate, string Status, bool Confidential, bool Hidden, string? ToName,
    IReadOnlyList<RecipientDto> To, string? Subject, string Urgency, string? FromDepartmentName, string? WrittenByName, string? WaitingFor, DateOnly? SentOn, DateOnly? DeliveredOn);

public sealed record OutgoingLetterPageDto(IReadOnlyList<OutgoingLetterRowDto> Items, int Total);

public sealed record OutgoingActionsDto(bool Correct, bool Submit, bool TakeBack, bool Approve, bool Sign, bool SendBack, bool Number, bool Finalise, bool Dispatch, bool Deliver, bool Cancel);

/// <summary>A letter (Kind Letter) or an internal memo (Memo) the company writes.</summary>
public sealed record OutgoingLetterDto(Guid Id, Guid CompanyId, string Kind, string Language, string Status, string? Number, DateOnly? LetterDate, Guid? FromDepartmentId,
    string? FromDepartmentName, string? ToName, string? ToAddress, IReadOnlyList<RecipientDto> To, IReadOnlyList<RecipientDto> Copies, string? OutsideCopies, string Subject, string Body,
    string Urgency, bool Confidential, int Enclosures, Guid? InReplyToId, string? InReplyToNumber, Guid WrittenBy, string WrittenByName, IReadOnlyList<PersonChoiceDto> Reviewers,
    PersonChoiceDto Signer, string? SignerTitle, string? WaitingFor, DateTimeOffset? ApprovedAt, string? Channel, DateOnly? SentOn, DateOnly? DeliveredOn, string? ReceivedBy,
    DateTimeOffset? SignedAt, string? StampName, bool HasPdf, string? CheckCode, IReadOnlyList<MovementDto> Movements, OutgoingActionsDto Actions);

/// <summary>Whether the user has put their signature in Gebeta, and since when.</summary>
public sealed record SignatureDto(bool Exists, DateTimeOffset? Since);

/// <summary>A stamp of the company, with how many letters bear it and the number of the latest.</summary>
public sealed record StampDto(Guid Id, string Name, bool IsActive, int Uses, string? LastLetter);

/// <summary>
/// What Gebeta tells whoever scans the QR code of a letter, without sign-in: enough to compare with the paper. The subject and addressee of a confidential
/// letter are left out. Sha256 is the fingerprint of the final PDF, when there is one.
/// </summary>
public sealed record LetterCheckDto(string Company, string Kind, string Number, DateOnly Date, bool IsCancelled, bool Confidential, string? To, string? Subject, string Signer,
    string? SignerTitle, DateTimeOffset? SignedAt, string? StampName, DateOnly? SentOn, string? Sha256);

/// <summary>The address of this Gebeta for people outside, when the settings name one; otherwise the browser uses its own.</summary>
/// <param name="Site">Documents:PublicUrl, or empty: the address the browser has open.</param>
/// <param name="InstitutionPart">Before the code: empty with one institution, <c>alpha/</c> with several (/v/alpha/{code}).</param>
public sealed record CheckAddressDto(string? Site, string InstitutionPart = "");

/// <summary>A letter found by the search. Kind: Incoming, Letter or Memo. Party: the sender, or who it goes to.</summary>
public sealed record FoundLetterDto(Guid Id, string Kind, string? Number, DateOnly Date, string Party, string Subject, string Status, bool Confidential);

/// <summary>An open letter past its reply-by date. Holder is null while the office has it.</summary>
public sealed record OverdueLetterDto(Guid Id, string Number, bool Hidden, string? SenderName, string? Subject, string Urgency, DateOnly ReplyBy, int DaysLate, RecipientDto? Holder,
    DateTimeOffset? LastRemindedAt, bool CanRemind);

/// <summary>
/// A line of a printed register. Incoming: Party is the sender, Person who it was dispatched to, DoneOn the day it was closed. Outgoing: Party is the
/// addressee, Person the signer, DoneOn the day it was delivered. Only number, date and status of a confidential letter the reader may not open.
/// </summary>
public sealed record RegisterRowDto(Guid Id, string Number, DateOnly Date, string Status, bool Hidden, string? Party, string? Reference, DateOnly? LetterDate, string? Subject, int? Enclosures,
    string? Person, DateOnly? SentOn, string? Channel, string? ReceivedBy, DateOnly? DoneOn);
