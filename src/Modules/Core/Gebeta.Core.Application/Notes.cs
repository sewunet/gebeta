using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Notes;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Notes;

public sealed record WriteNoteCommand(Guid CompanyId, Guid EntityId, string Text) : ICommand<NoteDto>;

public sealed record ListNotesQuery(Guid CompanyId, Guid EntityId) : IQuery<IReadOnlyList<NoteDto>>;

/// <summary>
/// Notes on records. Whoever may read a record may read its notes and write one: a note does not change the record. The owning module says which
/// permission reads the record (<see cref="IRecordPermissions"/>); a record no module claims is refused.
/// </summary>
public sealed class NoteHandler(INoteRepository notes, ICompanyAccess access, ICurrentUser currentUser, IEnumerable<IRecordPermissions> records,
    IPermissionChecker permissions, Companies.ICoreUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<WriteNoteCommand, NoteDto>, IQueryHandler<ListNotesQuery, IReadOnlyList<NoteDto>>
{
    public async Task<Result<NoteDto>> Handle(WriteNoteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await MayReadAsync(command.CompanyId, command.EntityId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Record", command.EntityId);
        }

        var written = Note.Write(command.CompanyId, command.EntityId, command.Text);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        var note = written.Value;
        note.CreatedAt = clock.GetUtcNow();
        note.CreatedBy = currentUser.Username;
        notes.Add(note);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(note);
    }

    public async Task<Result<IReadOnlyList<NoteDto>>> Handle(ListNotesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await MayReadAsync(query.CompanyId, query.EntityId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Record", query.EntityId);
        }

        return Result.Success<IReadOnlyList<NoteDto>>(
            (await notes.ForEntityAsync(query.CompanyId, query.EntityId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    private async Task<bool> MayReadAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (recordId == Guid.Empty || !await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        foreach (var module in records)
        {
            if (await module.ForAsync(companyId, recordId, cancellationToken).ConfigureAwait(false) is { } guard)
            {
                return await permissions.HasPermissionAsync(guard.Read, cancellationToken).ConfigureAwait(false);
            }
        }

        return false;
    }

    private static NoteDto ToDto(Note n) => new(n.Id, n.EntityId, n.Text, n.CreatedAt, n.CreatedBy);
}
