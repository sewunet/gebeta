using Gebeta.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Documents.Application;

/// <summary>Finds letters in and out by number, sender or addressee, reference, subject and text: only those the user may open.</summary>
public sealed record FindLettersQuery(Guid CompanyId, string? Text) : IQuery<IReadOnlyList<FoundLetterDto>>;

/// <summary>Open letters past their reply-by date, the longest overdue first.</summary>
public sealed record OverdueLettersQuery(Guid CompanyId) : IQuery<IReadOnlyList<OverdueLetterDto>>;

/// <summary>A register for a period, in the order of its numbers, to print and bind.</summary>
public sealed record PrintRegisterQuery(Guid CompanyId, RegisterKind Kind, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<RegisterRowDto>>;

public enum RegisterKind
{
    Incoming,
    Letters,
    Memos,
}

/// <param name="Actor">Letters this person wrote, approved or received are theirs to find.</param>
/// <param name="Incoming">They also see the register of incoming letters.</param>
/// <param name="Outgoing">They also see the register of outgoing letters and memos.</param>
/// <param name="Confidential">Confidential letters in those registers too.</param>
public sealed record LetterReader(Actor Actor, bool Incoming, bool Outgoing, bool Confidential);

public interface IRegisterRepository
{
    Task<IReadOnlyList<IncomingLetter>> FindIncomingAsync(Guid companyId, string text, LetterReader reader, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutgoingLetter>> FindOutgoingAsync(Guid companyId, string text, LetterReader reader, int take, CancellationToken cancellationToken);
}

public sealed class RegistersHandler(IRegisterRepository registers, ILetterRepository incoming, IOutgoingRepository outgoing, LetterAccess access, IPermissionChecker permissions, TimeProvider clock)
    : IQueryHandler<FindLettersQuery, IReadOnlyList<FoundLetterDto>>, IQueryHandler<OverdueLettersQuery, IReadOnlyList<OverdueLetterDto>>,
      IQueryHandler<PrintRegisterQuery, IReadOnlyList<RegisterRowDto>>
{
    public const int MostFound = 50, MostOverdue = 500, MostPrinted = 2000;
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    public async Task<Result<IReadOnlyList<FoundLetterDto>>> Handle(FindLettersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.Text?.Trim() is not { Length: >= 2 and <= 200 } text)
        {
            return Result.Success<IReadOnlyList<FoundLetterDto>>([]);
        }

        var reader = new LetterReader(actor, await permissions.HasPermissionAsync(DocumentsPermissions.IncomingRead, cancellationToken).ConfigureAwait(false),
            await permissions.HasPermissionAsync(DocumentsPermissions.OutgoingRead, cancellationToken).ConfigureAwait(false), await access.SeesConfidentialAsync(cancellationToken).ConfigureAwait(false));
        var came = await registers.FindIncomingAsync(query.CompanyId, text, reader, MostFound, cancellationToken).ConfigureAwait(false);
        var went = await registers.FindOutgoingAsync(query.CompanyId, text, reader, MostFound, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<FoundLetterDto>>([.. came.Select(l => new FoundLetterDto(l.Id, "Incoming", l.Number, l.ReceivedOn, l.SenderName, l.Subject, l.Status.ToString(), l.Confidential))
            .Concat(went.Select(l => new FoundLetterDto(l.Id, l.Kind.ToString(), l.Number, l.LetterDate ?? Day(l.CreatedAt), Addressee(l), l.Subject, l.Status.ToString(), l.Confidential)))
            .OrderByDescending(l => l.Date).Take(MostFound)]);
    }

    public async Task<Result<IReadOnlyList<OverdueLetterDto>>> Handle(OverdueLettersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = Day(clock.GetUtcNow());
        var all = await access.SeesConfidentialAsync(cancellationToken).ConfigureAwait(false);
        var (items, _) = await incoming.ListAsync(query.CompanyId, new LetterFilter("overdue", null, null, null, 1), today, all ? null : actor, MostOverdue, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<OverdueLetterDto>>([.. items.OrderBy(l => l.ReplyBy).ThenBy(l => l.CreatedAt).Select(l =>
        {
            var hidden = l.Confidential && !all && !l.WasSentTo(actor);
            var holder = hidden ? null : l.Holder;
            return new OverdueLetterDto(l.Id, l.Number, hidden, hidden ? null : l.SenderName, hidden ? null : l.Subject, l.Urgency.ToString(), l.ReplyBy!.Value, today.DayNumber - l.ReplyBy.Value.DayNumber,
                holder is null ? null : new RecipientDto(holder.DepartmentId, holder.DepartmentName, holder.UserId, holder.UserName), l.LastRemindedAt, !hidden && l.CanRemind(actor, today, clock.GetUtcNow()));
        })]);
    }

    public async Task<Result<IReadOnlyList<RegisterRowDto>>> Handle(PrintRegisterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await access.ActorAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } actor)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (!await permissions.HasPermissionAsync(query.Kind == RegisterKind.Incoming ? DocumentsPermissions.IncomingRead : DocumentsPermissions.OutgoingRead, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.From > query.To)
        {
            return Error.Validation("The period ends before it begins.");
        }

        var all = await access.SeesConfidentialAsync(cancellationToken).ConfigureAwait(false);
        var filter = new LetterFilter("all", null, query.From, query.To, 1);
        List<RegisterRowDto> rows;
        int total;
        if (query.Kind == RegisterKind.Incoming)
        {
            (var items, total) = await incoming.ListAsync(query.CompanyId, filter, Day(clock.GetUtcNow()), all ? null : actor, MostPrinted, cancellationToken).ConfigureAwait(false);
            rows = [.. items.Reverse().Select(l => Row(l, l.Confidential && !all && !l.WasSentTo(actor)))];
        }
        else
        {
            (var items, total) = await outgoing.ListAsync(query.CompanyId, query.Kind == RegisterKind.Memos ? OutgoingKind.Memo : OutgoingKind.Letter, filter, all ? null : actor, MostPrinted, cancellationToken)
                .ConfigureAwait(false);
            rows = [.. items.Reverse().Where(l => l.Number is not null).Select(l => Row(l, l.Confidential && !all && !l.IsKnownTo(actor)))];
        }

        return total > MostPrinted ? Error.Validation($"These are {total} letters; print at most {MostPrinted} at a time. Choose a shorter period.") : Result.Success<IReadOnlyList<RegisterRowDto>>(rows);
    }

    private static RegisterRowDto Row(IncomingLetter l, bool hidden)
    {
        var sent = l.Movements.LastOrDefault(m => m.Kind is MovementKind.Dispatched);
        var row = new RegisterRowDto(l.Id, l.Number, l.ReceivedOn, l.Status.ToString(), hidden, null, null, null, null, null, null, null, null, null, null);
        return hidden ? row : row with
        {
            Party = l.SenderName, Reference = l.SenderReference, LetterDate = l.LetterDate, Subject = l.Subject, Enclosures = l.Enclosures, Person = sent?.To?.DepartmentName ?? sent?.To?.UserName,
            SentOn = sent is null ? null : Day(sent.At), Channel = l.Channel.ToString(), DoneOn = l.Status == LetterStatus.Closed ? Day(l.Movements.Last(m => m.Kind == MovementKind.Closed).At) : null,
        };
    }

    private static RegisterRowDto Row(OutgoingLetter l, bool hidden)
    {
        var row = new RegisterRowDto(l.Id, l.Number!, l.LetterDate!.Value, l.Status.ToString(), hidden, null, null, null, null, null, null, null, null, null, null);
        return hidden ? row : row with
        {
            Party = Addressee(l), Subject = l.Subject, Enclosures = l.Enclosures, Person = l.SignerName, SentOn = l.SentOn, Channel = l.Channel?.ToString(), ReceivedBy = l.ReceivedBy, DoneOn = l.DeliveredOn,
        };
    }

    private static string Addressee(OutgoingLetter l) => l.Kind == OutgoingKind.Letter ? l.ToName ?? string.Empty : string.Join(", ", l.To.Select(t => t.DepartmentName ?? t.UserName));

    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Addis).DateTime);
}
