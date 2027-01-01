using Gebeta.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Modularity;

/// <summary>
/// <c>GET /api/history/{id}</c>: the change history of any audited record, from whichever installed module keeps it (each module keeps its own,
/// <see cref="IChangeHistory"/>). Needs <see cref="HistoryRead"/> and access to the record's company.
/// </summary>
public static class ChangeHistoryEndpoint
{
    /// <summary>Granted with core.* (Core Administrator) and to the roles that keep records (see Core's seed).</summary>
    public const string HistoryRead = "core.history.read";

    public static IEndpointRouteBuilder MapChangeHistory(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet("/api/history/{id:guid}", async (Guid id, IEnumerable<IChangeHistory> modules, IEnumerable<IPrivateRecords> privacy, ICompanyAccess access, CancellationToken ct) =>
            {
                foreach (var module in privacy)
                {
                    if (await module.IsHiddenAsync(id, ct).ConfigureAwait(false))
                    {
                        return Results.NotFound();
                    }
                }

                var rows = new List<ChangeRecord>();
                foreach (var module in modules)
                {
                    rows.AddRange(await module.ForAsync(id, ct).ConfigureAwait(false));
                }

                foreach (var company in rows.Where(r => r.CompanyId is not null).Select(r => r.CompanyId!.Value).Distinct())
                {
                    if (!await access.CanAccessAsync(company, ct).ConfigureAwait(false))
                    {
                        return Results.NotFound();
                    }
                }

                rows = await NamedAsync(rows, modules, privacy, ct).ConfigureAwait(false);
                return Results.Ok(rows.OrderByDescending(r => r.At).ThenBy(r => r.Field, StringComparer.Ordinal).ToList());
            })
            .WithTags("Platform").WithName("ChangeHistory").RequirePermission(HistoryRead);
        return endpoints;
    }

    /// <summary>
    /// A changed reference (SectionId from one section to another) holds ids. Each module names its own records among them,
    /// whichever module the record is in; a record since deleted, or hidden from the user, is left without a name.
    /// </summary>
    private static async Task<List<ChangeRecord>> NamedAsync(List<ChangeRecord> rows, IEnumerable<IChangeHistory> modules, IEnumerable<IPrivateRecords> privacy,
        CancellationToken ct)
    {
        static Guid? IdOf(string? value) => Guid.TryParse(value, out var g) ? g : null;
        static bool IsReference(ChangeRecord r) =>
            r.Field is { Length: > 2 } f && f.EndsWith("Id", StringComparison.Ordinal) && (r.OldValue is null || IdOf(r.OldValue) is not null)
            && (r.NewValue is null || IdOf(r.NewValue) is not null);

        var ids = rows.Where(IsReference).SelectMany(r => new[] { IdOf(r.OldValue), IdOf(r.NewValue) }).OfType<Guid>().ToHashSet();
        if (ids.Count == 0)
        {
            return rows;
        }

        var names = new Dictionary<Guid, string>();
        foreach (var module in modules)
        {
            foreach (var (id, name) in await module.NamesAsync(ids, ct).ConfigureAwait(false))
            {
                names.TryAdd(id, name);
            }
        }

        foreach (var id in names.Keys.ToList())
        {
            foreach (var module in privacy)
            {
                if (await module.IsHiddenAsync(id, ct).ConfigureAwait(false))
                {
                    names.Remove(id);
                    break;
                }
            }
        }

        string? Name(string? value) => IdOf(value) is { } id && names.TryGetValue(id, out var name) ? name : null;
        return rows.Select(r => IsReference(r) ? r with { OldValue = Name(r.OldValue), NewValue = Name(r.NewValue) } : r).ToList();
    }
}
