using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Items;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Items;

public sealed record CreateItemCommand(Guid CompanyId, string Code, string Name, string Uom, string? Group, bool IsStockItem,
    IReadOnlyList<ItemUnitDto>? Units = null, string? BuyingUnit = null, string? SellingUnit = null, bool TracksBatches = false, int? ShelfLifeDays = null,
    bool TracksSerials = false, int? WarrantyDays = null) : ICommand<ItemDto>;

/// <param name="Units">All the other units, replacing those there; null leaves the units as they are.</param>
/// <param name="TracksBatches">Null leaves batches and shelf life as they are.</param>
/// <param name="TracksSerials">Null leaves serial numbers and the warranty as they are.</param>
public sealed record UpdateItemCommand(Guid Id, string Name, string Uom, string? Group, bool IsStockItem, bool IsActive,
    IReadOnlyList<ItemUnitDto>? Units = null, string? BuyingUnit = null, string? SellingUnit = null, bool? TracksBatches = null, int? ShelfLifeDays = null,
    bool? TracksSerials = null, int? WarrantyDays = null) : ICommand<ItemDto>;

public sealed record ListItemsQuery(Guid CompanyId) : IQuery<IReadOnlyList<ItemDto>>;

public sealed record GetItemQuery(Guid Id) : IQuery<ItemDto>;

public sealed class ItemHandler(IItemRepository items, ICompanyAccess access, Companies.ICoreUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<CreateItemCommand, ItemDto>, ICommandHandler<UpdateItemCommand, ItemDto>, IQueryHandler<ListItemsQuery, IReadOnlyList<ItemDto>>,
      IQueryHandler<GetItemQuery, ItemDto>, IItemDirectory
{
    public async Task<Result<ItemDto>> Handle(CreateItemCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var created = Item.Create(command.CompanyId, command.Code, command.Name, command.Uom, command.Group, command.IsStockItem);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        if (command.Units is { } units && created.Value.SetUnits(ToUnits(units), command.BuyingUnit, command.SellingUnit) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        if ((command.TracksBatches || command.ShelfLifeDays is not null) && created.Value.SetBatches(command.TracksBatches, command.ShelfLifeDays) is { IsFailure: true } noBatches)
        {
            return noBatches.Error!;
        }

        if ((command.TracksSerials || command.WarrantyDays is not null) && created.Value.SetSerials(command.TracksSerials, command.WarrantyDays) is { IsFailure: true } noSerials)
        {
            return noSerials.Error!;
        }

        if (await items.CodeExistsAsync(command.CompanyId, created.Value.Code, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"Item {created.Value.Code} already exists.");
        }

        created.Value.CreatedAt = clock.GetUtcNow();
        items.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(created.Value);
    }

    public async Task<Result<ItemDto>> Handle(UpdateItemCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Error.NotFound("Item", command.Id);
        }

        // Units taken away first, so the stock unit can change in the same save once no other unit counts in it.
        if (command.Units is { Count: 0 })
        {
            _ = item.SetUnits([], null, null);
        }

        var updated = item.Update(command.Name, command.Uom, command.Group, command.IsStockItem, command.IsActive);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        if (command.Units is { Count: > 0 } units && item.SetUnits(ToUnits(units), command.BuyingUnit, command.SellingUnit) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        // Whatever is being turned off goes first, so an item can move from batches to serial numbers (or back) in one save.
        if (command.TracksSerials is false && item.SetSerials(false, command.WarrantyDays) is { IsFailure: true } serialsOff)
        {
            return serialsOff.Error!;
        }

        if (command.TracksBatches is { } tracks && item.SetBatches(tracks, command.ShelfLifeDays) is { IsFailure: true } noBatches)
        {
            return noBatches.Error!;
        }

        if (command.TracksSerials is true && item.SetSerials(true, command.WarrantyDays) is { IsFailure: true } noSerials)
        {
            return noSerials.Error!;
        }

        item.ModifiedAt = clock.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(item);
    }

    public async Task<Result<IReadOnlyList<ItemDto>>> Handle(ListItemsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<ItemDto>>((await items.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    public async Task<Result<ItemDto>> Handle(GetItemQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var item = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return item is null ? Error.NotFound("Item", query.Id) : ToDto(item);
    }

    async Task<ItemInfo?> IItemDirectory.GetAsync(Guid itemId, CancellationToken cancellationToken) =>
        await items.GetAsync(itemId, cancellationToken).ConfigureAwait(false) is { } i ? ToInfo(i) : null;

    async Task<IReadOnlyList<ItemInfo>> IItemDirectory.ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await items.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Select(ToInfo).ToList();

    private async Task<Item?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return item is not null && await access.CanAccessAsync(item.CompanyId, cancellationToken).ConfigureAwait(false) ? item : null;
    }

    private static ItemInfo ToInfo(Item i) => new(i.Id, i.CompanyId, i.Code, i.Name, i.Uom, i.IsStockItem, i.IsActive, i.Group, i.Units, i.TracksBatches, i.ShelfLifeDays,
        i.TracksSerials, i.WarrantyDays);

    private static List<ItemUnit> ToUnits(IReadOnlyList<ItemUnitDto> units) => units.Select(u => new ItemUnit(u.Name, u.Size)).ToList();

    private static ItemDto ToDto(Item i) => new(i.Id, i.CompanyId, i.Code, i.Name, i.Uom, i.Group, i.IsStockItem, i.IsActive,
        i.Units.Select(u => new ItemUnitDto(u.Name, u.Size)).ToList(), i.BuyingUnit, i.SellingUnit, i.TracksBatches, i.ShelfLifeDays,
        i.TracksSerials, i.WarrantyDays);
}
