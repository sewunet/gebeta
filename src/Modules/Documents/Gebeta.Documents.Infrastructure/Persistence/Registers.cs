using System.Globalization;
using Gebeta.Application;
using Gebeta.Documents.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Microsoft.EntityFrameworkCore;

namespace Gebeta.Documents.Infrastructure.Persistence;

/// <summary>
/// Amharic writes the same sound with different letters, and people choose freely: ሠላም or ሰላም, ፀሐይ or ጸሀይ. A search compares both sides with every such
/// letter replaced by one of its kind.
/// </summary>
internal static class SameSound
{
    public static readonly string From, To;

    static SameSound()
    {
        var (from, to) = (new System.Text.StringBuilder(), new System.Text.StringBuilder());
        foreach (var (variant, common) in new[] { ('ሐ', 'ሀ'), ('ኀ', 'ሀ'), ('ሠ', 'ሰ'), ('ዐ', 'አ'), ('ፀ', 'ጸ') })
        {
            for (var order = 0; order < 7; order++)
            {
                from.Append((char)(variant + order));
                to.Append(OneA((char)(common + order)));
            }
        }

        // ha and a are read the same in the first and fourth order: ሀ and ሃ, አ and ኣ.
        from.Append("ሃኣ");
        to.Append("ሀአ");
        (From, To) = (from.ToString(), to.ToString());
    }

    private static char OneA(char letter) => letter switch { 'ሃ' => 'ሀ', 'ኣ' => 'አ', _ => letter };

    public static string Of(string text) => string.Concat(text.Select(c => From.IndexOf(c, StringComparison.Ordinal) is >= 0 and var i ? To[i] : c));

    /// <summary>PostgreSQL's translate(); only inside a query.</summary>
    public static string Translate(string? text, string from, string to) => throw new NotSupportedException();
}

internal sealed class RegisterRepository(DocumentsDbContext db) : IRegisterRepository
{
    public async Task<IReadOnlyList<IncomingLetter>> FindIncomingAsync(Guid companyId, string text, LetterReader reader, int take, CancellationToken cancellationToken)
    {
        var (me, mine, register, confidential) = (reader.Actor.UserId, reader.Actor.Departments.ToList(), reader.Incoming, reader.Confidential);
        var (like, from, to) = (LetterRepository.Pattern(text), SameSound.From, SameSound.To);

        // LetterAccess.MayOpenAsync
        return await db.IncomingLetters.AsNoTracking().Where(l => l.CompanyId == companyId
                && ((register && (confidential || !l.Confidential)) || l.RegisteredBy == me || EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me)
                    || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d)))
                && (EF.Functions.ILike(l.Number, like, "\\") || EF.Functions.ILike(SameSound.Translate(l.SenderName, from, to), like, "\\")
                    || EF.Functions.ILike(SameSound.Translate(l.Subject, from, to), like, "\\") || (l.SenderReference != null && EF.Functions.ILike(l.SenderReference, like, "\\"))
                    || (l.Notes != null && EF.Functions.ILike(SameSound.Translate(l.Notes, from, to), like, "\\"))))
            .OrderByDescending(l => l.ReceivedOn).ThenByDescending(l => l.CreatedAt).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OutgoingLetter>> FindOutgoingAsync(Guid companyId, string text, LetterReader reader, int take, CancellationToken cancellationToken)
    {
        var (me, mine, register, confidential) = (reader.Actor.UserId, reader.Actor.Departments.ToList(), reader.Outgoing, reader.Confidential);
        var (like, from, to) = (LetterRepository.Pattern(text), SameSound.From, SameSound.To);
        return await db.OutgoingLetters.AsNoTracking().Where(l => l.CompanyId == companyId
                && ((register && (confidential || !l.Confidential) && (l.Number != null || l.Status == OutgoingStatus.Approved)) || l.WrittenBy == me
                    || EF.Property<List<Guid>>(l, "_shownTo").Contains(me) || EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me)
                    || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d)))
                && ((l.Number != null && EF.Functions.ILike(l.Number, like, "\\")) || (l.ToName != null && EF.Functions.ILike(SameSound.Translate(l.ToName, from, to), like, "\\"))
                    || EF.Functions.ILike(SameSound.Translate(l.Subject, from, to), like, "\\") || EF.Functions.ILike(SameSound.Translate(l.Body, from, to), like, "\\")))
            .OrderByDescending(l => l.LetterDate == null).ThenByDescending(l => l.LetterDate).ThenByDescending(l => l.CreatedAt).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Open letters past their reply-by date by at least the threshold's days: for the office and whoever else the rule names, every day it runs.</summary>
internal sealed class OverdueLettersCondition(DocumentsDbContext db) : IAlertCondition
{
    public string Id => "documents.overdue-letters";
    public string Name => "Overdue letters";
    public string Description => "Letters from outside that are still open the given number of days after their reply-by date.";
    public string RequiredPermission => DocumentsPermissions.IncomingRead;
    public AlertThreshold? Threshold { get; } = new("days", 1, 1, 90);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var last = context.Today.AddDays(-context.Threshold);
        var found = await db.IncomingLetters.AsNoTracking()
            .Where(l => l.CompanyId == context.CompanyId && l.ReplyBy <= last && (l.Status == LetterStatus.Registered || l.Status == LetterStatus.Dispatched || l.Status == LetterStatus.Accepted))
            .OrderBy(l => l.ReplyBy).ThenBy(l => l.Number).Take(AlertLimits.MaxItems).ToListAsync(cancellationToken).ConfigureAwait(false);

        // Those told may read the register, but not every confidential letter in it: such a letter gives only its number.
        return found.Select(l => new AlertItem(l.Id.ToString("N"),
            string.Create(CultureInfo.InvariantCulture, $"{l.Number}: {context.Today.DayNumber - l.ReplyBy!.Value.DayNumber} days late{(l.Confidential ? "" : $", with {l.HolderUserName ?? l.HolderDepartmentName ?? "the office"}")}"),
            l.Confidential ? "Confidential · ሚስጥራዊ" : $"{l.SenderName}: {l.Subject}", "IncomingLetter", l.Id)).ToList();
    }
}
