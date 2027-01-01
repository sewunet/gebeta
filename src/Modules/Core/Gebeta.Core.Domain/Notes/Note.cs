using Gebeta.SharedKernel;

namespace Gebeta.Core.Domain.Notes;

/// <summary>
/// A note written on a record of any module, shown in the side panel beside the record's form with its history and attachments: "Called the
/// supplier, the goods come Monday." Kept by Core for every module; the record is named only by its id and company, as for attachments. A note is a
/// log: it is not changed or removed afterwards.
/// </summary>
public sealed class Note : Entity
{
    public const int MaxLength = 4000;

    private Note() => Text = string.Empty;

    public Guid CompanyId { get; private set; }

    /// <summary>The record the note is on (an invoice, an employee, a purchase order...).</summary>
    public Guid EntityId { get; private set; }

    public string Text { get; private set; }

    public static Result<Note> Write(Guid companyId, Guid entityId, string? text)
    {
        var body = (text ?? string.Empty).Trim();
        if (entityId == Guid.Empty)
        {
            return Error.Validation("Say which record the note is on.");
        }

        if (body.Length == 0)
        {
            return Error.Validation("Write the note first.");
        }

        if (body.Length > MaxLength)
        {
            return Error.Validation($"A note is at most {MaxLength} characters.");
        }

        return new Note { CompanyId = companyId, EntityId = entityId, Text = body };
    }
}

public interface INoteRepository
{
    Task<IReadOnlyList<Note>> ForEntityAsync(Guid companyId, Guid entityId, CancellationToken cancellationToken);
    void Add(Note note);
}
