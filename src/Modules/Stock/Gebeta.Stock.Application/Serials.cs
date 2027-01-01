using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Application;

/// <summary>Serial numbers found by their number (or part of it), narrowed by item, warehouse and state: at most 200.</summary>
public sealed record SearchSerialsQuery(Guid CompanyId, Guid? ItemId, Guid? WarehouseId, SerialState? State, string? Search) : IQuery<IReadOnlyList<SerialDto>>;

/// <summary>A serial number and every movement it has made.</summary>
public sealed record GetSerialQuery(Guid Id) : IQuery<SerialDetailDto>;

public sealed class SerialHandler(IStockRepository stock, IItemDirectory items, ICompanyAccess access, TimeProvider clock)
    : IQueryHandler<SearchSerialsQuery, IReadOnlyList<SerialDto>>, IQueryHandler<GetSerialQuery, SerialDetailDto>
{
    public const int Limit = 200;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(3));

    public async Task<Result<IReadOnlyList<SerialDto>>> Handle(SearchSerialsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var found = await stock.SearchSerialsAsync(query.CompanyId, query.ItemId, query.WarehouseId, query.State, query.Search, Limit, cancellationToken).ConfigureAwait(false);
        var catalogue = (await items.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var warehouses = (await stock.ListWarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        return Result.Success<IReadOnlyList<SerialDto>>(found.Select(s => ToDto(s, catalogue, warehouses, Today)).ToList());
    }

    public async Task<Result<SerialDetailDto>> Handle(GetSerialQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var serial = await stock.GetSerialAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (serial is null || !await access.CanAccessAsync(serial.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Serial number", query.Id);
        }

        var catalogue = (await items.ListAsync(serial.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var warehouses = (await stock.ListWarehousesAsync(serial.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var history = await stock.SerialHistoryAsync(serial.Id, cancellationToken).ConfigureAwait(false);
        var vouchers = (await stock.GetEntriesAsync(history.Select(m => m.VoucherId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Id);
        string? Code(Guid? id) => id is { } w ? warehouses.GetValueOrDefault(w)?.Code : null;
        return new SerialDetailDto(ToDto(serial, catalogue, warehouses, Today),
            history.Select(m => new SerialMoveDto(m.PostingDate, m.VoucherId, vouchers.GetValueOrDefault(m.VoucherId)?.Name, Code(m.FromWarehouseId), Code(m.ToWarehouseId),
                m.StateAfter.ToString(), m.IsCancelled)).ToList());
    }

    internal static SerialDto ToDto(SerialNo s, IReadOnlyDictionary<Guid, ItemInfo> catalogue, IReadOnlyDictionary<Guid, Warehouse> warehouses, DateOnly today)
    {
        var item = catalogue.GetValueOrDefault(s.ItemId);
        return new SerialDto(s.Id, s.ItemId, item?.Code ?? "?", item?.Name ?? string.Empty, s.Number, s.State.ToString(), s.WarehouseId,
            s.WarehouseId is { } w ? warehouses.GetValueOrDefault(w)?.Code : null, s.PartyName, s.ReceivedOn, s.DeliveredOn, s.WarrantyUntil, s.UnderWarranty(today), s.Source);
    }
}
