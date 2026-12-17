using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Guarantees;
using Gebeta.Selling.Domain.Orders;
using Gebeta.Selling.Domain.Quotations;
using Microsoft.EntityFrameworkCore;

namespace Gebeta.Selling.Infrastructure.Persistence;

/// <summary>Which permissions guard this module's records, for the files attached to them (see <see cref="IRecordPermissions"/>).</summary>
internal sealed class SellingRecordPermissions(SellingDbContext db) : IRecordPermissions
{
    public async Task<RecordPermissions?> ForAsync(Guid companyId, Guid recordId, CancellationToken cancellationToken)
    {
        if (await db.Set<SalesOrder>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SellingPermissions.OrdersRead, SellingPermissions.OrdersCreate);
        }
        // The tender notice, specifications and the signed bid go with the quotation; the scanned CPO or bank guarantee with the guarantee.
        if (await db.Set<SalesQuotation>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SellingPermissions.QuotationsRead, SellingPermissions.QuotationsManage);
        }

        if (await db.Set<SalesGuarantee>().AsNoTracking().AnyAsync(e => e.Id == recordId && e.CompanyId == companyId, cancellationToken).ConfigureAwait(false))
        {
            return new RecordPermissions(SellingPermissions.GuaranteesRead, SellingPermissions.GuaranteesManage);
        }

        return null;
    }
}
