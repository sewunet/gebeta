using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

public sealed record CreateMenuCommand(Guid CompanyId, string Name) : ICommand<MenuDto>;

public sealed record ChangeMenuCommand(Guid Id, string Name, bool IsActive) : ICommand<MenuDto>;

/// <param name="Name">Leave out to use the item's name.</param>
/// <param name="Packaging">Per portion, taken away or delivered; leave out when it needs none.</param>
public sealed record MenuLineInput(Guid ItemId, string? Name, string? AmharicName, string Section, decimal Price, bool IsFasting, decimal Packaging = 0m);

public sealed record SetMenuContentsCommand(Guid Id, IReadOnlyList<MenuSection> Sections, IReadOnlyList<MenuLineInput> Lines) : ICommand<MenuDto>;

public sealed record SetSoldOutCommand(Guid Id, Guid ItemId, bool SoldOut) : ICommand<MenuDto>;

public sealed record ListMenusQuery(Guid CompanyId) : IQuery<IReadOnlyList<MenuDto>>;

/// <summary>Menus: sections, dishes with prices in English and Amharic, fasting dishes, and dishes sold out during service.</summary>
public sealed class MenusHandler(
    IRestaurantRepository restaurant,
    IItemDirectory items,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IRestaurantUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateMenuCommand, MenuDto>,
      ICommandHandler<ChangeMenuCommand, MenuDto>,
      ICommandHandler<SetMenuContentsCommand, MenuDto>,
      ICommandHandler<SetSoldOutCommand, MenuDto>,
      IQueryHandler<ListMenusQuery, IReadOnlyList<MenuDto>>
{
    public async Task<Result<MenuDto>> Handle(CreateMenuCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Menu menu;
        try
        {
            menu = Menu.Create(command.CompanyId, command.Name);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await NameTakenAsync(menu, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A menu named {menu.Name} exists.");
        }

        menu.CreatedAt = clock.GetUtcNow();
        menu.CreatedBy = currentUser.Username;
        restaurant.Add(menu);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(menu);
    }

    public async Task<Result<MenuDto>> Handle(ChangeMenuCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async menu =>
        {
            menu.Rename(command.Name);
            if (await NameTakenAsync(menu, cancellationToken).ConfigureAwait(false))
            {
                return Error.Conflict($"A menu named {menu.Name} exists.");
            }

            if (!command.IsActive && (await restaurant.ListOutletsAsync(menu.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => o.UsesMenu(menu.Id)) is { } outlet)
            {
                return Error.Conflict($"{outlet.Name} uses this menu; choose another there first.");
            }

            menu.SetActive(command.IsActive);
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MenuDto>> Handle(SetMenuContentsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, async menu =>
        {
            var catalogue = (await items.ListAsync(menu.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
            var lines = new List<MenuLine>();
            foreach (var l in command.Lines ?? [])
            {
                if (!catalogue.TryGetValue(l.ItemId, out var item))
                {
                    return Error.Validation("Put items of this company on the menu.");
                }

                lines.Add(new MenuLine(item.Id, item.Code, string.IsNullOrWhiteSpace(l.Name) ? item.Name : l.Name, l.AmharicName, l.Section, l.Price, l.IsFasting, false, l.Packaging));
            }

            if ((command.Sections ?? []).SelectMany(s => s.AddOns ?? []).FirstOrDefault(a => a.ItemId is { } id && !catalogue.ContainsKey(id)) is { } addOn)
            {
                return Error.Validation($"{addOn.Name}: choose an item of this company.");
            }

            menu.ReplaceContents(command.Sections ?? [], lines);
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MenuDto>> Handle(SetSoldOutCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, menu =>
        {
            menu.SetSoldOut(command.ItemId, command.SoldOut);
            return Task.FromResult<Error?>(null);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MenuDto>>> Handle(ListMenusQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await restaurant.ListMenusAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<Result<MenuDto>> ChangeAsync(Guid id, Func<Menu, Task<Error?>> change, CancellationToken cancellationToken)
    {
        var menu = await restaurant.GetMenuAsync(id, cancellationToken).ConfigureAwait(false);
        if (menu is null || !await access.CanAccessAsync(menu.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Menu", id);
        }

        try
        {
            if (await change(menu).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        menu.ModifiedAt = clock.GetUtcNow();
        menu.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(menu);
    }

    private async Task<bool> NameTakenAsync(Menu menu, CancellationToken cancellationToken) =>
        (await restaurant.ListMenusAsync(menu.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(m => m.Id != menu.Id && string.Equals(m.Name, menu.Name, StringComparison.OrdinalIgnoreCase));

    private static MenuDto ToDto(Menu m) => new(m.Id, m.CompanyId, m.Name, m.IsActive, m.Sections.Select(ToDto).ToList(),
        m.Lines.Select(l => new MenuLineDto(l.ItemId, l.ItemCode, l.Name, l.AmharicName, l.Section, l.Price, l.IsFasting, l.IsSoldOut, l.Packaging)).ToList());

    internal static MenuSectionDto ToDto(MenuSection s) => new(s.Name, s.AmharicName, (s.AddOns ?? []).Select(a => new AddOnDto(a.Name, a.AmharicName, a.Price, a.ItemId, a.Quantity)).ToList());
}
