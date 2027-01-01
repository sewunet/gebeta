using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Microsoft.EntityFrameworkCore;

namespace Gebeta.Microfinance.Infrastructure.Persistence;

/// <summary>
/// Which permissions guard this module's records, for the files attached to them (see <see cref="IRecordPermissions"/>): a member's ID copy and
/// photo, a loan's application form, guarantee letters and committee minute.
/// </summary>
internal sealed class MicrofinanceRecordPermissions(MicrofinanceDbContext db) : IRecordPermissions
{
    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.Set<Member>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(MicrofinancePermissions.MembersRead, MicrofinancePermissions.MembersEdit);
        }

        if (await db.Set<Loan>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(MicrofinancePermissions.LoansRead, MicrofinancePermissions.LoansCreate);
        }

        // The general assembly's minute that declared a dividend.
        if (await db.Set<DividendRun>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(MicrofinancePermissions.ReportsRead, MicrofinancePermissions.DividendsPost);
        }

        return null;
    }
}
