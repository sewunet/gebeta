using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using Gebeta.Application;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Gebeta.Persistence;

/// <summary>A row of a module's change history (table <c>audit_change</c> in the module's schema). Written with the change, in the same save.</summary>
public sealed class AuditChange
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid EntityId { get; init; }
    public string EntityType { get; init; } = string.Empty;
    public Guid? CompanyId { get; init; }
    public DateTimeOffset ChangedAt { get; init; }
    public string ChangedBy { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public string? Field { get; init; }
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
}

public static class ChangeHistoryModel
{
    public const string Table = "audit_change";
    private const int MaxValue = 500;

    /// <summary>Bookkeeping fields every entity has; their changes are the change itself, not news.</summary>
    private static readonly HashSet<string> Ignored = [nameof(Entity.CreatedAt), nameof(Entity.CreatedBy), nameof(Entity.ModifiedAt), nameof(Entity.ModifiedBy)];

    /// <summary>
    /// A reference to another record: a Guid property named …Id. When the code or name kept beside it changed too (Canal
    /// beside CanalId, ProcedureCode beside ProcedureId), that row says what changed and the reference is left out.
    /// Otherwise its ids are kept, and the history endpoint shows the names of the records in their place.
    /// </summary>
    internal static bool IsReference(string name, Type type) =>
        name.EndsWith("Id", StringComparison.Ordinal) && name.Length > 2 && (Nullable.GetUnderlyingType(type) ?? type) == typeof(Guid);

    /// <summary>Whether another field changed with a reference says what it now points to: Canal or CanalCode for CanalId.</summary>
    internal static bool HasReadablePartner(string reference, IEnumerable<string> changed)
    {
        var stem = reference[..^2];
        return changed.Any(f => f != reference && f.StartsWith(stem, StringComparison.Ordinal) && !f.EndsWith("Id", StringComparison.Ordinal));
    }

    /// <summary>A row of a reference to another record: a …Id field whose values are Guids (or empty).</summary>
    public static bool IsReference(string? field, string? oldValue, string? newValue) =>
        field is { Length: > 2 } && field.EndsWith("Id", StringComparison.Ordinal)
        && (oldValue is null || Guid.TryParse(oldValue, out _)) && (newValue is null || Guid.TryParse(newValue, out _));

    /// <summary>The rows as a reader sees them: rows saved before partners were left out may still have a reference whose partner changed in the same save.</summary>
    internal static IEnumerable<AuditChange> ForReading(IReadOnlyList<AuditChange> rows)
    {
        var saves = rows.ToLookup(r => (r.EntityId, r.ChangedAt));
        foreach (var row in rows)
        {
            if (!IsReference(row.Field, row.OldValue, row.NewValue) || !HasReadablePartner(row.Field!, saves[(row.EntityId, row.ChangedAt)].Select(r => r.Field ?? "")))
            {
                yield return row;
            }
        }
    }

    public static ModelBuilder AddChangeHistory(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<AuditChange>(b =>
        {
            b.ToTable(Table);
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(c => c.EntityId).HasColumnName("entity_id");
            b.Property(c => c.EntityType).HasColumnName("entity_type").HasMaxLength(100).IsRequired();
            b.Property(c => c.CompanyId).HasColumnName("company_id");
            b.Property(c => c.ChangedAt).HasColumnName("changed_at");
            b.Property(c => c.ChangedBy).HasColumnName("changed_by").HasMaxLength(140).IsRequired();
            b.Property(c => c.Action).HasColumnName("action").HasMaxLength(20).IsRequired();
            b.Property(c => c.Field).HasColumnName("field").HasMaxLength(100);
            b.Property(c => c.OldValue).HasColumnName("old_value").HasMaxLength(MaxValue);
            b.Property(c => c.NewValue).HasColumnName("new_value").HasMaxLength(MaxValue);
            b.HasIndex(c => new { c.EntityId, c.ChangedAt }).HasDatabaseName("ix_audit_change_entity");
        });
        return modelBuilder;
    }

    /// <summary>The history rows for the audited entities about to be saved: one per changed field, or one for a record created or deleted.</summary>
    internal static List<AuditChange> Collect(ChangeTracker tracker, string user, DateTimeOffset now)
    {
        var rows = new List<AuditChange>();
        foreach (var entry in tracker.Entries().Where(e => e.Entity is IAudited && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            var id = ((IAudited)entry.Entity).HistoryOwnerId ?? (entry.Property(nameof(Entity.Id)).CurrentValue is Guid g ? g : Guid.Empty);
            var type = entry.Metadata.ClrType.Name;
            var company = entry.Metadata.FindProperty("CompanyId") is not null ? entry.Property("CompanyId").CurrentValue as Guid? : type == "Company" ? id : null;
            AuditChange Row(string action, string? field = null, string? oldValue = null, string? newValue = null) => new()
            {
                EntityId = id, EntityType = type, CompanyId = company, ChangedAt = now, ChangedBy = user, Action = action, Field = field, OldValue = oldValue, NewValue = newValue,
            };

            switch (entry.State)
            {
                case EntityState.Added:
                    rows.Add(Row("Created"));
                    break;
                case EntityState.Deleted:
                    rows.Add(Row("Deleted"));
                    break;
                default:
                    var changed = entry.Properties.Where(p => p.IsModified && !Ignored.Contains(p.Metadata.Name)
                        && !Equals(p.OriginalValue, p.CurrentValue)
                        && !(p.Metadata.GetValueComparer() is { } comparer && comparer.Equals(p.OriginalValue, p.CurrentValue))).ToList();
                    var names = changed.Select(p => p.Metadata.Name.TrimStart('_')).ToList();
                    foreach (var property in changed)
                    {
                        var field = property.Metadata.Name.TrimStart('_');
                        if (IsReference(field, property.Metadata.ClrType))
                        {
                            if (!HasReadablePartner(field, names))
                            {
                                rows.Add(Row("Changed", field, Format(property.OriginalValue), Format(property.CurrentValue))); // named when read
                            }

                            continue;
                        }

                        rows.Add(property is { OriginalValue: IEnumerable<string> before, CurrentValue: IEnumerable<string> after }
                            ? Row("Changed", field, Names(before.Except(after)), Names(after.Except(before))) // what was taken away, what was added
                            : property.CurrentValue is IEnumerable and not string
                            ? Row("Changed", field) // a list (lines, allocations): the document itself shows it
                            : Row("Changed", field, Format(property.OriginalValue), Format(property.CurrentValue)));
                    }

                    break;
            }
        }

        return rows;
    }

    private static string? Names(IEnumerable<string> names)
    {
        var text = string.Join(", ", names);
        return text.Length == 0 ? null : text.Length <= MaxValue ? text : text[..(MaxValue - 1)] + "…";
    }

    private static string? Format(object? value)
    {
        var text = value switch
        {
            null => null,
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset t => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
        return text is { Length: > MaxValue } ? text[..MaxValue] : text;
    }

    /// <summary>Who is saving: the signed-in user, or "system" for background work (event consumers, the scheduler).</summary>
    internal static string UserOf(DbContext context)
    {
        try
        {
            var user = context.GetService<ICurrentUser>();
            return user.IsAuthenticated && !string.IsNullOrWhiteSpace(user.Username) ? user.Username : "system";
        }
        catch (InvalidOperationException)
        {
            return "system"; // no application services (tools, tests)
        }
    }
}

/// <summary>A module's <see cref="IChangeHistory"/>, read from its own <c>audit_change</c> table.</summary>
public sealed class ModuleChangeHistory<TContext>(TContext db) : IChangeHistory
    where TContext : ModuleDbContext
{
    public async Task<IReadOnlyList<ChangeRecord>> ForAsync(Guid entityId, CancellationToken cancellationToken)
    {
        var rows = await db.Set<AuditChange>().AsNoTracking().Where(c => c.EntityId == entityId).OrderByDescending(c => c.ChangedAt).ThenBy(c => c.Field)
            .Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);
        return ChangeHistoryModel.ForReading(rows)
            .Select(c => new ChangeRecord(c.EntityId, c.EntityType, c.CompanyId, c.ChangedAt, c.ChangedBy, c.Action, c.Field, c.OldValue, c.NewValue)).ToList();
    }

    /// <summary>One query over every table of the module that has a name for its rows: the ids looked up by primary key.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var sql = NameSql.GetOrAdd(db.GetType(), _ => BuildNameSql(db.Model));
        if (ids.Count == 0 || sql is null)
        {
            return new Dictionary<Guid, string>();
        }

        var found = await db.Database.SqlQueryRaw<RecordName>(sql, ids.Distinct().ToArray()).ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.Where(f => !string.IsNullOrWhiteSpace(f.Name)).GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First().Name!.Trim());
    }

    private static readonly ConcurrentDictionary<Type, string?> NameSql = new();

    private static readonly string[] NameColumns = ["Name", "FullName", "Title", "Number", "Code", "Label", "Subject"];

    private sealed record RecordName(Guid Id, string? Name);

    /// <summary>
    /// SELECT id, name FROM each table WHERE id = ANY(ids), joined by UNION ALL. The name: code and name, an employee's
    /// number and names, or else the first of name, full name, title, number, code, label, subject.
    /// </summary>
    private static string? BuildNameSql(IModel model)
    {
        var parts = new List<string>();
        var tables = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in model.GetEntityTypes().Where(t => t.BaseType is null && !t.IsOwned() && t.GetTableName() is not null && t.ClrType != typeof(AuditChange)))
        {
            var key = type.FindPrimaryKey()?.Properties;
            if (key is not [{ Name: nameof(Entity.Id) } id] || id.ClrType != typeof(Guid))
            {
                continue;
            }

            var table = StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
            string? Column(string name) =>
                type.FindProperty(name) is { } p && p.ClrType == typeof(string) && p.GetColumnName(table) is { } c ? $"\"{c}\"" : null;
            var (code, name, number) = (Column("Code"), Column("Name"), Column("Number"));
            var (first, father) = (Column("FirstName"), Column("FatherName"));
            var expression = first is not null
                ? $"concat_ws(' · ', {number ?? "NULL"}, concat_ws(' ', {first}, {father ?? "NULL"}))"
                : code is not null && name is not null ? $"concat_ws(' · ', {code}, {name})"
                : number is not null && name is not null ? $"concat_ws(' · ', {number}, {name})"
                : NameColumns.Select(Column).FirstOrDefault(c => c is not null);
            var qualified = type.GetSchema() is { } schema ? $"\"{schema}\".\"{table.Name}\"" : $"\"{table.Name}\"";
            if (expression is null || !tables.Add(qualified))
            {
                continue;
            }

            parts.Add($"SELECT \"{id.GetColumnName(table)}\" AS \"Id\", CAST({expression} AS text) AS \"Name\" FROM {qualified} WHERE \"{id.GetColumnName(table)}\" = ANY({{0}})");
        }

        return parts.Count == 0 ? null : string.Join("\nUNION ALL\n", parts);
    }
}
