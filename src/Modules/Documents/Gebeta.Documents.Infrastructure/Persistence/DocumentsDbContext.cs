using Gebeta.Application;
using Gebeta.Documents.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.Modularity;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Documents.Infrastructure.Persistence;

/// <summary>The Documentation Office's database: PostgreSQL schema <c>documents</c>, with its own migration history.</summary>
public sealed class DocumentsDbContext(DbContextOptions<DocumentsDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IDocumentsUnitOfWork
{
    public const string SchemaName = "documents";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<IncomingLetter> IncomingLetters => Set<IncomingLetter>();
    public DbSet<OutgoingLetter> OutgoingLetters => Set<OutgoingLetter>();
    public DbSet<Signature> Signatures => Set<Signature>();
    public DbSet<Stamp> Stamps => Set<Stamp>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDbFunction(typeof(SameSound).GetMethod(nameof(SameSound.Translate))!).HasName("translate").IsBuiltIn();
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class IncomingLetterConfiguration : IEntityTypeConfiguration<IncomingLetter>
{
    public void Configure(EntityTypeBuilder<IncomingLetter> builder)
    {
        builder.ToTable("incoming_letter");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Number).HasMaxLength(100).IsRequired();
        builder.HasIndex(l => new { l.CompanyId, l.Number }).IsUnique();
        builder.HasIndex(l => new { l.CompanyId, l.CreatedAt });
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.SenderName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.SenderReference).HasMaxLength(80);
        builder.Property(l => l.Subject).HasMaxLength(300).IsRequired();
        builder.Property(l => l.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Urgency).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Notes).HasMaxLength(2000);
        builder.Property(l => l.HolderDepartmentName).HasMaxLength(140);
        builder.Property(l => l.HolderUserName).HasMaxLength(140);
        builder.Property<List<LetterMovement>>("_movements").HasColumnName("movements").IsJsonList();
        builder.Property<List<Guid>>("_sentToUsers").HasColumnName("sent_to_users").IsRequired();
        builder.Property<List<Guid>>("_sentToDepartments").HasColumnName("sent_to_departments").IsRequired();
        builder.Ignore(l => l.Movements);
        builder.Ignore(l => l.SentToUsers);
        builder.Ignore(l => l.SentToDepartments);
        builder.Ignore(l => l.Holder);
        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
        builder.Ignore(l => l.DomainEvents);
    }
}

internal sealed class OutgoingLetterConfiguration : IEntityTypeConfiguration<OutgoingLetter>
{
    public void Configure(EntityTypeBuilder<OutgoingLetter> builder)
    {
        builder.ToTable("outgoing_letter");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Number).HasMaxLength(100);
        builder.HasIndex(l => new { l.CompanyId, l.Number }).IsUnique(); // drafts have no number, and PostgreSQL lets any number of nulls through
        builder.HasIndex(l => new { l.CompanyId, l.CreatedAt });
        builder.HasIndex(l => l.WaitingForId);
        builder.HasIndex(l => l.InReplyToId);
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Language).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Urgency).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.FromDepartmentName).HasMaxLength(140);
        builder.Property(l => l.ToName).HasMaxLength(200);
        builder.Property(l => l.ToAddress).HasMaxLength(500);
        builder.Property(l => l.OutsideCopies).HasMaxLength(1000);
        builder.Property(l => l.Subject).HasMaxLength(300).IsRequired();
        builder.Property(l => l.Body).HasMaxLength(20_000).IsRequired();
        builder.Property(l => l.InReplyToNumber).HasMaxLength(100);
        builder.Property(l => l.WrittenByName).HasMaxLength(140).IsRequired();
        builder.Property(l => l.SignerName).HasMaxLength(140).IsRequired();
        builder.Property(l => l.SignerTitle).HasMaxLength(140);
        builder.Property(l => l.ReceivedBy).HasMaxLength(140);
        builder.Property(l => l.StampName).HasMaxLength(100);
        builder.Property(l => l.PdfSha256).HasMaxLength(64);
        builder.Property(l => l.CheckCode).HasMaxLength(22);
        builder.HasIndex(l => l.CheckCode).IsUnique();
        builder.HasIndex(l => l.StampId);
        builder.HasIndex(l => l.SignatureFileId);
        builder.Property<List<Recipient>>("_to").HasColumnName("sent_to").IsJsonList();
        builder.Property<List<Recipient>>("_copies").HasColumnName("copies").IsJsonList();
        builder.Property<List<Person>>("_reviewers").HasColumnName("reviewers").IsJsonList();
        builder.Property<List<LetterMovement>>("_movements").HasColumnName("movements").IsJsonList();
        builder.Property<List<Guid>>("_shownTo").HasColumnName("shown_to").IsRequired();
        builder.Property<List<Guid>>("_sentToUsers").HasColumnName("sent_to_users").IsRequired();
        builder.Property<List<Guid>>("_sentToDepartments").HasColumnName("sent_to_departments").IsRequired();
        foreach (var computed in new[]
        {
            nameof(OutgoingLetter.To), nameof(OutgoingLetter.Copies), nameof(OutgoingLetter.Reviewers), nameof(OutgoingLetter.Movements), nameof(OutgoingLetter.ShownTo),
            nameof(OutgoingLetter.SentToUsers), nameof(OutgoingLetter.SentToDepartments), nameof(OutgoingLetter.WaitingForName), nameof(OutgoingLetter.DomainEvents),
        })
        {
            builder.Ignore(computed);
        }

        builder.Property(l => l.CreatedBy).HasMaxLength(140);
        builder.Property(l => l.ModifiedBy).HasMaxLength(140);
    }
}

internal sealed class SignatureConfiguration : IEntityTypeConfiguration<Signature>
{
    public void Configure(EntityTypeBuilder<Signature> builder)
    {
        builder.ToTable("signature");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => s.UserId).IsUnique();
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class StampConfiguration : IEntityTypeConfiguration<Stamp>
{
    public void Configure(EntityTypeBuilder<Stamp> builder)
    {
        builder.ToTable("stamp");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.CompanyId);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class SealRepository(DocumentsDbContext db) : ISealRepository
{
    public Task<Signature?> SignatureOfAsync(Guid userId, CancellationToken cancellationToken) => db.Signatures.FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);

    public Task<Stamp?> StampAsync(Guid id, CancellationToken cancellationToken) => db.Stamps.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StampDto>> StampsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var stamps = await db.Stamps.AsNoTracking().Where(s => s.CompanyId == companyId).OrderByDescending(s => s.IsActive).ThenBy(s => s.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var uses = await db.OutgoingLetters.AsNoTracking().Where(l => l.CompanyId == companyId && l.StampId != null).GroupBy(l => l.StampId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken).ConfigureAwait(false);
        var rows = new List<StampDto>();
        foreach (var s in stamps)
        {
            var last = uses.ContainsKey(s.Id) ? await db.OutgoingLetters.AsNoTracking().Where(l => l.StampId == s.Id).OrderByDescending(l => l.ModifiedAt).Select(l => l.Number)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) : null;
            rows.Add(new StampDto(s.Id, s.Name, s.IsActive, uses.GetValueOrDefault(s.Id), last));
        }

        return rows;
    }

    public void Add(Signature signature) => db.Signatures.Add(signature);

    public void Remove(Signature signature) => db.Signatures.Remove(signature);

    public void Add(Stamp stamp) => db.Stamps.Add(stamp);
}

internal sealed class DocumentsNumbers(DocumentsDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IDocumentsNumbers;

internal sealed class LetterRepository(DocumentsDbContext db) : ILetterRepository
{
    public Task<IncomingLetter?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.IncomingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<IncomingLetter?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.IncomingLetters.FromSql($"SELECT * FROM documents.incoming_letter WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public Task<(IReadOnlyList<IncomingLetter> Items, int Total)> ListAsync(Guid companyId, LetterFilter filter, DateOnly today, Actor? reader, int pageSize,
        CancellationToken cancellationToken)
    {
        var query = db.IncomingLetters.AsNoTracking().Where(l => l.CompanyId == companyId);
        query = filter.Show switch
        {
            null or "" or "all" => query,
            "open" => Open(query),
            "overdue" => Open(query).Where(l => l.ReplyBy < today),
            var s when Enum.TryParse<LetterStatus>(s, ignoreCase: true, out var status) => query.Where(l => l.Status == status),
            _ => query,
        };
        if (filter.From is { } from)
        {
            query = query.Where(l => l.ReceivedOn >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(l => l.ReceivedOn <= to);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = Pattern(filter.Search);
            var everything = reader is null;
            var (me, mine) = (reader?.UserId ?? Guid.Empty, reader?.Departments.ToList() ?? []);
            query = query.Where(l => EF.Functions.ILike(l.Number, text, "\\")
                || ((everything || !l.Confidential || l.RegisteredBy == me || EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me)
                        || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d)))
                    && (EF.Functions.ILike(SameSound.Translate(l.SenderName, SameSound.From, SameSound.To), text, "\\") || EF.Functions.ILike(SameSound.Translate(l.Subject, SameSound.From, SameSound.To), text, "\\") || (l.SenderReference != null && EF.Functions.ILike(l.SenderReference, text, "\\")))));
        }

        return PageAsync(query.OrderByDescending(l => l.CreatedAt), filter.Page, pageSize, cancellationToken);
    }

    public Task<(IReadOnlyList<IncomingLetter> Items, int Total)> ListOfAsync(Guid companyId, Actor reader, bool all, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (me, mine) = (reader.UserId, reader.Departments.ToList());
        var query = db.IncomingLetters.AsNoTracking().Where(l => l.CompanyId == companyId);
        query = all
            ? query.Where(l => EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me) || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d)))
            : query.Where(l => (l.Status == LetterStatus.Dispatched || l.Status == LetterStatus.Accepted)
                && (l.HolderUserId == me || (l.HolderUserId == null && l.HolderDepartmentId != null && mine.Contains(l.HolderDepartmentId.Value))));
        return all ? PageAsync(query.OrderByDescending(l => l.CreatedAt), page, pageSize, cancellationToken)
            : PageAsync(query.OrderBy(l => l.ReplyBy ?? DateOnly.MaxValue).ThenByDescending(l => l.CreatedAt), page, pageSize, cancellationToken); // what is due first
    }

    public void Add(IncomingLetter letter) => db.IncomingLetters.Add(letter);

    private static IQueryable<IncomingLetter> Open(IQueryable<IncomingLetter> query) =>
        query.Where(l => l.Status == LetterStatus.Registered || l.Status == LetterStatus.Dispatched || l.Status == LetterStatus.Accepted);

    /// <summary>An ILIKE pattern that finds the text anywhere, with one letter for each sound (<see cref="SameSound"/>; the column needs the same), and % and _ as ordinary characters (escape character \).</summary>
    internal static string Pattern(string search) =>
        "%" + SameSound.Of(search.Trim()).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    internal static async Task<(IReadOnlyList<T> Items, int Total)> PageAsync<T>(IQueryable<T> query, int page, int size, CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        return (await query.Skip((Math.Clamp(page, 1, 100_000) - 1) * size).Take(size).ToListAsync(cancellationToken).ConfigureAwait(false), total);
    }
}

internal sealed class OutgoingRepository(DocumentsDbContext db) : IOutgoingRepository
{
    public Task<OutgoingLetter?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.OutgoingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<OutgoingLetter?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        db.OutgoingLetters.FromSql($"SELECT * FROM documents.outgoing_letter WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);

    public Task<(IReadOnlyList<OutgoingLetter> Items, int Total)> ListAsync(Guid companyId, OutgoingKind? kind, LetterFilter filter, Actor? reader, int pageSize,
        CancellationToken cancellationToken)
    {
        // OutgoingLetter.IsInRegister
        var query = db.OutgoingLetters.AsNoTracking().Where(l => l.CompanyId == companyId && (l.Number != null || l.Status == OutgoingStatus.Approved));
        if (kind is not null)
        {
            query = query.Where(l => l.Kind == kind);
        }

        query = filter.Show switch
        {
            null or "" or "all" => query,
            "open" => query.Where(l => l.Status == OutgoingStatus.Approved || l.Status == OutgoingStatus.Numbered),
            "undelivered" => query.Where(l => l.Status == OutgoingStatus.Dispatched && l.Kind == OutgoingKind.Letter && l.DeliveredOn == null),
            var s when Enum.TryParse<OutgoingStatus>(s, ignoreCase: true, out var status) => query.Where(l => l.Status == status),
            _ => query,
        };
        if (filter.From is { } from)
        {
            query = query.Where(l => l.LetterDate >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(l => l.LetterDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = LetterRepository.Pattern(filter.Search);
            var everything = reader is null;
            var (me, mine) = (reader?.UserId ?? Guid.Empty, reader?.Departments.ToList() ?? []);
            query = query.Where(l => (l.Number != null && EF.Functions.ILike(l.Number, text, "\\"))
                || ((everything || !l.Confidential || l.WrittenBy == me || EF.Property<List<Guid>>(l, "_shownTo").Contains(me) || EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me)
                        || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d)))
                    && ((l.ToName != null && EF.Functions.ILike(SameSound.Translate(l.ToName, SameSound.From, SameSound.To), text, "\\")) || EF.Functions.ILike(SameSound.Translate(l.Subject, SameSound.From, SameSound.To), text, "\\"))));
        }

        // What waits for a number first, then the newest number.
        return LetterRepository.PageAsync(query.OrderBy(l => l.Number != null).ThenByDescending(l => l.LetterDate).ThenByDescending(l => l.Number), filter.Page, pageSize, cancellationToken);
    }

    public Task<(IReadOnlyList<OutgoingLetter> Items, int Total)> ListOfAsync(Guid companyId, Actor reader, MyOutgoingBox box, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (me, mine) = (reader.UserId, reader.Departments.ToList());
        var query = db.OutgoingLetters.AsNoTracking().Where(l => l.CompanyId == companyId);
        query = box switch
        {
            MyOutgoingBox.Written => query.Where(l => l.WrittenBy == me),
            MyOutgoingBox.Received => query.Where(l => EF.Property<List<Guid>>(l, "_sentToUsers").Contains(me) || EF.Property<List<Guid>>(l, "_sentToDepartments").Any(d => mine.Contains(d))),
            _ => query.Where(l => l.WaitingForId == me),
        };
        return LetterRepository.PageAsync(query.OrderByDescending(l => l.CreatedAt), page, pageSize, cancellationToken);
    }

    public async Task<IReadOnlyList<OutgoingLetter>> AnswersToAsync(Guid incomingId, CancellationToken cancellationToken) =>
        await db.OutgoingLetters.AsNoTracking().Where(l => l.InReplyToId == incomingId).OrderBy(l => l.CreatedAt).Take(100).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(OutgoingLetter letter) => db.OutgoingLetters.Add(letter);

    public Task<OutgoingLetter?> FindByCodeAsync(string checkCode, CancellationToken cancellationToken) =>
        db.OutgoingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.CheckCode == checkCode, cancellationToken);

    public Task<bool> NeedsSignatureAsync(Guid fileId, CancellationToken cancellationToken) =>
        db.OutgoingLetters.AnyAsync(l => l.SignatureFileId == fileId && l.PdfFileId == null && l.Status != OutgoingStatus.Cancelled && l.Status != OutgoingStatus.Dispatched, cancellationToken);
}

/// <summary>
/// A letter's scans and change history are as private as the letter. Core asks this before it opens either: a letter the user may not open is answered
/// as if it did not exist.
/// </summary>
internal sealed class LetterPrivacy(DocumentsDbContext db, LetterAccess access) : IRecordPermissions, IPrivateRecords
{
    /// <summary>In no list of permissions, so no role can be given it; only a wildcard role holds it.</summary>
    private const string Nobody = "documents.outgoing.locked";

    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        var letter = await db.IncomingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == recordId && l.CompanyId == companyId, cancellationToken).ConfigureAwait(false);
        return letter is not null && await MayOpenAsync(letter, cancellationToken).ConfigureAwait(false)
            ? new RecordPermissions(DocumentsPermissions.LettersWork, DocumentsPermissions.IncomingManage)
            : await ForOutgoingAsync(companyId, recordId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsHiddenAsync(Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.IncomingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == recordId, cancellationToken).ConfigureAwait(false) is { } letter)
        {
            return !await MayOpenAsync(letter, cancellationToken).ConfigureAwait(false);
        }

        return await db.OutgoingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == recordId, cancellationToken).ConfigureAwait(false) is { } outgoing
            && await ReaderAsync(outgoing, cancellationToken).ConfigureAwait(false) is null;
    }

    /// <summary>Its writer adds the enclosures while it is a draft; what goes round for approval stays as it is; the office adds the signed scan.</summary>
    private async Task<RecordPermissions?> ForOutgoingAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        var letter = await db.OutgoingLetters.AsNoTracking().FirstOrDefaultAsync(l => l.Id == recordId && l.CompanyId == companyId, cancellationToken).ConfigureAwait(false);
        return letter is null || await ReaderAsync(letter, cancellationToken).ConfigureAwait(false) is not { } reader ? null
            : new RecordPermissions(DocumentsPermissions.LettersWork,
                letter.CanCorrect(reader) ? DocumentsPermissions.LettersWork : letter.IsInRegister ? DocumentsPermissions.OutgoingManage : Nobody);
    }

    private async Task<Actor?> ReaderAsync(OutgoingLetter letter, CancellationToken cancellationToken) =>
        await access.ActorAsync(letter.CompanyId, cancellationToken, DocumentsPermissions.OutgoingManage).ConfigureAwait(false) is { } actor
            && await access.MayOpenAsync(letter, actor, cancellationToken).ConfigureAwait(false) ? actor : null;

    private async Task<bool> MayOpenAsync(IncomingLetter letter, CancellationToken cancellationToken) =>
        await access.ActorAsync(letter.CompanyId, cancellationToken).ConfigureAwait(false) is { } actor
            && await access.MayOpenAsync(letter, actor, cancellationToken).ConfigureAwait(false);
}

internal sealed class DocumentsMigrator(DocumentsDbContext db) : IModuleMigrator
{
    public string ModuleId => DocumentsModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class DocumentsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<DocumentsDbContext>
{
    public DocumentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DocumentsDbContext>();
        DocumentsDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new DocumentsDbContext(options.Options);
    }
}
