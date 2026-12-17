using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.SharedKernel;
using Gebeta.Stock.Application;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Infrastructure;

/// <summary>
/// An import LC closed in Buying (<see cref="ImportLandedCostRequested"/>): its costs are added to the goods received as a submitted landed cost, shared by value
/// and credited to Goods in Transit. The receipt must be a submitted receipt of the company whose reference is the LC's purchase order; otherwise the message
/// fails, is retried and then dead-lettered for a person to see.
/// </summary>
public sealed class ImportLandedCostRequestedConsumer(IStockRepository stock, IStockNumbers numbers, IStockUnitOfWork unitOfWork, LandedCostHandler landedCosts,
    TimeProvider clock) : IIntegrationEventConsumer<ImportLandedCostRequested>
{
    public async Task HandleAsync(ImportLandedCostRequested request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var receipt = await stock.GetEntryAsync(request.ReceiptId, cancellationToken).ConfigureAwait(false);
        if (receipt is null || receipt.CompanyId != request.CompanyId || receipt.Purpose != StockEntryPurpose.Receipt || receipt.Reference != request.OrderNumber)
        {
            throw new DomainException("stock.import_receipt", $"LC {request.LcNumber}: {request.ReceiptId} is not a receipt of {request.OrderNumber} in this company.");
        }

        var cost = LandedCost.Create(receipt, request.PostingDate,
            request.Charges.Select(c => new LandedCharge(c.Description, c.Amount, AllocationBasis.Value, c.AccountCode)).ToList(), null, $"Import costs of LC {request.LcNumber}");
        cost.AssignName(await numbers.NextAsync(cost.CompanyId, cost.DocumentType, LandedCostHandler.DefaultPattern, cost.PostingDate, cancellationToken).ConfigureAwait(false));
        cost.CreatedAt = clock.GetUtcNow();
        cost.CreatedBy = "buying";
        stock.Add(cost);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var applied = await landedCosts.ApplyInTransactionAsync(cost, receipt, submit: true, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            throw new DomainException("stock.import_landed_cost", $"LC {request.LcNumber}: {applied.Error!.Message}");
        }
    }
}
