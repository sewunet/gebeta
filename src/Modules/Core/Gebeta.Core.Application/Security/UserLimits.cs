using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Companies;
using Gebeta.Core.Domain.Security;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Security;

/// <summary>
/// How many active users a company may have (replaces <c>max_user_restriction</c>): a licence limit set in the deployment's configuration, not on any
/// screen, so a customer's administrator cannot raise it. <c>Users:MaxPerCompany</c> is the default (none: no limit); <c>Users:Companies</c> sets it for a
/// company by its abbreviation.
/// </summary>
public sealed class UserLimitOptions
{
    public const string Section = "Users";

    public int? MaxPerCompany { get; set; }

    public Dictionary<string, int> Companies { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int? MaxFor(Company company)
    {
        ArgumentNullException.ThrowIfNull(company);
        return Companies.TryGetValue(company.Abbreviation, out var max) ? max : MaxPerCompany;
    }
}

/// <summary>
/// Checks the user limit wherever a user gains a company or is reactivated. Every active user holding the company counts (invited ones too: their seat is
/// taken), as in the old system; users who see every company through their role and not through the list do not.
/// </summary>
public sealed class UserLimits(IUserRepository users, ICompanyRepository companies, UserLimitOptions options)
    : IQueryHandler<UserLimitsQuery, IReadOnlyList<UserLimitDto>>
{
    /// <summary>
    /// Call it inside the transaction that saves the user: a limited company is locked, so two people added at the same moment cannot share the last seat.
    /// Null when <paramref name="user"/> may hold <paramref name="companyIds"/> while active; otherwise why not.
    /// </summary>
    public async Task<Error?> CheckAsync(User user, IEnumerable<Guid> companyIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(companyIds);
        var wanted = companyIds.Distinct().Order().ToList(); // always locked in the same order
        if (wanted.Count == 0)
        {
            return null;
        }

        foreach (var companyId in wanted)
        {
            if (await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false) is not { } company || options.MaxFor(company) is not { } max)
            {
                continue;
            }

            await companies.LockAsync(companyId, cancellationToken).ConfigureAwait(false);
            var all = await users.ListAsync(cancellationToken).ConfigureAwait(false); // after the lock, to see who was added just before
            var others = all.Count(u => u.Id != user.Id && u.IsActive && u.CompanyIds.Contains(companyId));
            if (others + 1 > max)
            {
                return Error.Conflict($"{company.Name} may have at most {max} active users and has {others} already. Deactivate a user or take the company away " +
                    "from one first, or ask your supplier to raise the limit.");
            }
        }

        return null;
    }

    public async Task<Result<IReadOnlyList<UserLimitDto>>> Handle(UserLimitsQuery query, CancellationToken cancellationToken)
    {
        var all = await users.ListAsync(cancellationToken).ConfigureAwait(false);
        return (await companies.ListAsync(cancellationToken).ConfigureAwait(false)).OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new UserLimitDto(c.Id, c.Name, all.Count(u => u.IsActive && u.CompanyIds.Contains(c.Id)), options.MaxFor(c))).ToList();
    }
}

public sealed record UserLimitsQuery : IQuery<IReadOnlyList<UserLimitDto>>;
