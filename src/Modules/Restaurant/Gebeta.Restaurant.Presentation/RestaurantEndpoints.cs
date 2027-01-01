using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Restaurant.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Restaurant.Presentation;

public static class RestaurantEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var r = endpoints.MapGroup("/api/restaurant").WithTags("Restaurant");

        r.MapGet("/outlets", async (Guid companyId, IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListOutletsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListOutlets").RequirePermission(RestaurantPermissions.SetupRead);
        r.MapGet("/outlets/{id:guid}", async (Guid id, IQueryHandler<GetOutletQuery, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new GetOutletQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetOutlet").RequirePermission(RestaurantPermissions.SetupRead);
        r.MapPost("/outlets", async (CreateOutletCommand command, ICommandHandler<CreateOutletCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateOutlet").RequirePermission(RestaurantPermissions.SetupCreate);
        r.MapPut("/outlets/{id:guid}", async (Guid id, OutletDetails body, ICommandHandler<UpdateOutletCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateOutletCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateOutlet").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/floor", async (Guid id, FloorBody body, ICommandHandler<SetFloorCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new SetFloorCommand(id, body.Rooms), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetOutletFloor").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/stations", async (Guid id, StationsBody body, ICommandHandler<SetStationsCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new SetStationsCommand(id, body.Stations), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetOutletStations").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/menus", async (Guid id, MenusBody body, ICommandHandler<AssignMenusCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new AssignMenusCommand(id, body.MenuId, body.ServiceMenus, body.RoomMenus), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssignOutletMenus").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/accounts", async (Guid id, OutletAccounts accounts, ICommandHandler<SetOutletAccountsCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new SetOutletAccountsCommand(id, accounts), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetOutletAccounts").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/store", async (Guid id, StoreBody body, ICommandHandler<SetOutletStoreCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new SetOutletStoreCommand(id, body.WarehouseId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetOutletStore").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPut("/outlets/{id:guid}/guest-ordering", async (Guid id, GuestOrderingBody body, ICommandHandler<SetGuestOrderingCommand, OutletDto> h, CancellationToken ct) =>
                (await h.Handle(new SetGuestOrderingCommand(id, body.Enabled), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetGuestOrdering").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapPost("/outlets/{id:guid}/table-codes", async (Guid id, Guid? renew, ICommandHandler<TableCodesCommand, IReadOnlyList<TableCodeDto>> h, CancellationToken ct) =>
                (await h.Handle(new TableCodesCommand(id, renew), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TableCodes").RequirePermission(RestaurantPermissions.SetupEdit);
        r.MapGet("/outlets/{id:guid}/guest-requests", async (Guid id, IQueryHandler<ListGuestRequestsQuery, IReadOnlyList<GuestRequestDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGuestRequestsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListGuestRequests").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/guest-requests/{id:guid}/accept", async (Guid id, ICommandHandler<AcceptGuestRequestCommand, bool> h, CancellationToken ct) =>
                (await h.Handle(new AcceptGuestRequestCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AcceptGuestRequest").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/guest-requests/{id:guid}/refuse", async (Guid id, RefuseBody body, ICommandHandler<RefuseGuestRequestCommand, bool> h, CancellationToken ct) =>
                (await h.Handle(new RefuseGuestRequestCommand(id, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RefuseGuestRequest").RequirePermission(RestaurantPermissions.OrdersTake);

        // For guests, who have no account: the only endpoints of Gebeta that need no sign-in. The code of a table is all they accept, and all they change is a request.
        var guest = r.MapGroup("/guest/{code}").ForPublicPage(); // with several institutions, its address names the institution
        guest.MapGet("", async (string code, IQueryHandler<GuestMenuQuery, GuestMenuDto> h, CancellationToken ct) =>
                (await h.Handle(new GuestMenuQuery(code), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GuestMenu");
        guest.MapPost("/requests", async (string code, AskBody body, ICommandHandler<AskCommand, GuestAnswerDto> h, CancellationToken ct) =>
                (await h.Handle(new AskCommand(code, body.Id, body.Kind, body.Guests, body.Dishes), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GuestAsk").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(32 * 1024));
        guest.MapGet("/requests", async (string code, Guid[] ids, IQueryHandler<GuestAnswersQuery, IReadOnlyList<GuestAnswerDto>> h, CancellationToken ct) =>
                (await h.Handle(new GuestAnswersQuery(code, ids.Take(30).ToList()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GuestAnswers");
        r.MapGet("/stores", async (Guid companyId, IQueryHandler<ListStoresQuery, IReadOnlyList<RestaurantWarehouse>> h, CancellationToken ct) =>
                (await h.Handle(new ListStoresQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRestaurantStores").RequirePermission(RestaurantPermissions.SetupRead);
        r.MapGet("/recipes", async (Guid companyId, IQueryHandler<ListRecipesQuery, IReadOnlyList<RecipeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRecipesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRecipes").RequirePermission(RestaurantPermissions.RecipesRead);
        r.MapPut("/recipes/{itemId:guid}", async (Guid itemId, RecipeBody body, ICommandHandler<SetRecipeCommand, RecipeDto> h, CancellationToken ct) =>
                (await h.Handle(new SetRecipeCommand(body.CompanyId, itemId, body.Yield, body.Ingredients), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetRecipe").RequirePermission(RestaurantPermissions.RecipesEdit);
        r.MapDelete("/recipes/{itemId:guid}", async (Guid itemId, Guid companyId, ICommandHandler<RemoveRecipeCommand, bool> h, CancellationToken ct) =>
                (await h.Handle(new RemoveRecipeCommand(companyId, itemId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemoveRecipe").RequirePermission(RestaurantPermissions.RecipesDelete);
        r.MapGet("/outlets/{id:guid}/dish-costs", async (Guid id, IQueryHandler<DishCostsQuery, IReadOnlyList<DishCostDto>> h, CancellationToken ct) =>
                (await h.Handle(new DishCostsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DishCosts").RequirePermission(RestaurantPermissions.RecipesRead);
        r.MapGet("/outlets/{id:guid}/food-cost", async (Guid id, DateOnly from, DateOnly to, IQueryHandler<FoodCostQuery, FoodCostDto> h, CancellationToken ct) =>
                (await h.Handle(new FoodCostQuery(id, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FoodCost").RequirePermission(RestaurantPermissions.RecipesRead);
        r.MapGet("/reports/sales", async (Guid companyId, Guid? outletId, DateOnly from, DateOnly to, string? format, string? part, IQueryHandler<SalesReportQuery, SalesReportDto> h,
                CancellationToken ct) =>
            {
                var result = await h.Handle(new SalesReportQuery(companyId, outletId, from, to), ct).ConfigureAwait(false);
                return result.IsSuccess && CsvFile.Requested(format) ? SalesCsv(result.Value, part) : result.ToHttp();
            })
            .WithName("RestaurantSalesReport").RequirePermission(RestaurantPermissions.ReportsRead);
        r.MapGet("/outlets/{id:guid}/menu", async (Guid id, ServiceType service, Guid? roomId, DateOnly? date, IQueryHandler<OfferedMenuQuery, OfferedMenuDto> h, CancellationToken ct) =>
                (await h.Handle(new OfferedMenuQuery(id, service, roomId, date), ct).ConfigureAwait(false)).ToHttp())
            .WithName("OfferedMenu").RequirePermission(RestaurantPermissions.SetupRead);

        r.MapGet("/menus", async (Guid companyId, IQueryHandler<ListMenusQuery, IReadOnlyList<MenuDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListMenusQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMenus").RequirePermission(RestaurantPermissions.SetupRead);
        r.MapPost("/menus", async (CreateMenuCommand command, ICommandHandler<CreateMenuCommand, MenuDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateMenu").RequirePermission(RestaurantPermissions.MenusCreate);
        r.MapPut("/menus/{id:guid}", async (Guid id, MenuBody body, ICommandHandler<ChangeMenuCommand, MenuDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeMenuCommand(id, body.Name, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeMenu").RequirePermission(RestaurantPermissions.MenusEdit);
        r.MapPut("/menus/{id:guid}/contents", async (Guid id, ContentsBody body, ICommandHandler<SetMenuContentsCommand, MenuDto> h, CancellationToken ct) =>
                (await h.Handle(new SetMenuContentsCommand(id, body.Sections, body.Lines), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetMenuContents").RequirePermission(RestaurantPermissions.MenusEdit);
        r.MapPut("/menus/{id:guid}/items/{itemId:guid}/sold-out", async (Guid id, Guid itemId, SoldOutBody body, ICommandHandler<SetSoldOutCommand, MenuDto> h, CancellationToken ct) =>
                (await h.Handle(new SetSoldOutCommand(id, itemId, body.SoldOut), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetSoldOut").RequirePermission(RestaurantPermissions.SoldOut);

        r.MapGet("/fasting-days", async (DateOnly from, DateOnly to, IQueryHandler<FastingDaysQuery, IReadOnlyList<FastingDayDto>> h, CancellationToken ct) =>
                (await h.Handle(new FastingDaysQuery(from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FastingDays").RequirePermission(RestaurantPermissions.SetupRead);

        r.MapGet("/outlets/{id:guid}/shifts", async (Guid id, IQueryHandler<ListShiftsQuery, IReadOnlyList<ShiftDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListShiftsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRestaurantShifts").RequirePermission(RestaurantPermissions.ShiftsOperate);
        r.MapPost("/shifts", async (OpenShiftCommand command, ICommandHandler<OpenShiftCommand, ShiftDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("OpenRestaurantShift").RequirePermission(RestaurantPermissions.ShiftsOperate);
        r.MapPost("/shifts/{id:guid}/close", async (Guid id, CloseShiftBody body, ICommandHandler<CloseShiftCommand, ShiftDto> h, CancellationToken ct) =>
                (await h.Handle(new CloseShiftCommand(id, body.CountedCash, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseRestaurantShift").RequirePermission(RestaurantPermissions.ShiftsOperate);

        r.MapGet("/outlets/{id:guid}/orders", async (Guid id, DateOnly? day, IQueryHandler<ListOrdersQuery, IReadOnlyList<OrderDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListOrdersQuery(id, day), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRestaurantOrders").RequirePermission(RestaurantPermissions.OrdersRead);
        r.MapGet("/outlets/{id:guid}/waiters", async (Guid id, IQueryHandler<ListWaitersQuery, IReadOnlyList<WaiterDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListWaitersQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListWaiters").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/orders/{id:guid}/bill-printed", async (Guid id, ICommandHandler<BillPrintedCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new BillPrintedCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RestaurantBillPrinted").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/bills/preview", async (PreviewBillQuery query, IQueryHandler<PreviewBillQuery, BillDto> h, CancellationToken ct) =>
                (await h.Handle(query, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewRestaurantBill").RequirePermission(RestaurantPermissions.OrdersRead);
        r.MapPost("/bills", async (PayBillCommand command, ICommandHandler<PayBillCommand, BillDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayRestaurantBill").RequirePermission(RestaurantPermissions.BillsTake);
        r.MapGet("/outlets/{id:guid}/bills", async (Guid id, DateOnly? day, IQueryHandler<ListBillsQuery, IReadOnlyList<BillDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBillsQuery(id, day), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRestaurantBills").RequirePermission(RestaurantPermissions.BillsTake);
        r.MapPut("/bills/{id:guid}/fiscal-receipt", async (Guid id, FiscalReceiptBody body, ICommandHandler<FiscalReceiptCommand, BillDto> h, CancellationToken ct) =>
                (await h.Handle(new FiscalReceiptCommand(id, body.Number), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetRestaurantFiscalReceipt").RequirePermission(RestaurantPermissions.BillsTake);
        r.MapPost("/bills/{id:guid}/refund", async (Guid id, RefundBody body, ICommandHandler<RefundBillCommand, BillDto> h, CancellationToken ct) =>
                (await h.Handle(new RefundBillCommand(id, body.Key, body.Method, body.Amount, body.TransactionNumber, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RefundRestaurantBill").RequirePermission(RestaurantPermissions.BillsRefund);
        r.MapGet("/outlets/{id:guid}/kitchen", async (Guid id, Guid? stationId, IQueryHandler<KitchenQuery, IReadOnlyList<KitchenTicketDto>> h, CancellationToken ct) =>
                (await h.Handle(new KitchenQuery(id, stationId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("KitchenTickets").RequirePermission(RestaurantPermissions.KitchenWork);
        r.MapPut("/orders/{id:guid}/tickets/{ticketId:guid}", async (Guid id, Guid ticketId, TicketBody body, ICommandHandler<MoveTicketCommand, KitchenTicketDto> h, CancellationToken ct) =>
                (await h.Handle(new MoveTicketCommand(id, ticketId, body.Status), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MoveKitchenTicket").RequirePermission(RestaurantPermissions.KitchenWork);
        r.MapPost("/orders/{id:guid}/tickets/{ticketId:guid}/serve", async (Guid id, Guid ticketId, ICommandHandler<ServeTicketCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ServeTicketCommand(id, ticketId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ServeKitchenTicket").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapGet("/orders/{id:guid}", async (Guid id, IQueryHandler<GetOrderQuery, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new GetOrderQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetRestaurantOrder").RequirePermission(RestaurantPermissions.OrdersRead);
        r.MapPost("/orders", async (PlaceOrderCommand command, ICommandHandler<PlaceOrderCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PlaceRestaurantOrder").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/orders/{id:guid}/dishes", async (Guid id, DishesBody body, ICommandHandler<SendDishesCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new SendDishesCommand(id, body.Key, body.Dishes), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SendDishes").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPut("/orders/{id:guid}/guest", async (Guid id, OrderGuest body, ICommandHandler<ChangeGuestCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeGuestCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeOrderGuest").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPut("/orders/{id:guid}/tables", async (Guid id, TablesBody body, ICommandHandler<SeatOrderCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new SeatOrderCommand(id, body.TableIds), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SeatOrder").RequirePermission(RestaurantPermissions.OrdersTake);
        r.MapPost("/orders/{id:guid}/merge", async (Guid id, MergeBody body, ICommandHandler<MergeOrdersCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new MergeOrdersCommand(id, body.OtherId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MergeOrders").RequirePermission(RestaurantPermissions.OrdersManage);
        r.MapPut("/orders/{id:guid}/waiter", async (Guid id, WaiterBody body, ICommandHandler<ChangeWaiterCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeWaiterCommand(id, body.WaiterId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeOrderWaiter").RequirePermission(RestaurantPermissions.OrdersManage);
        r.MapPost("/orders/{id:guid}/cancel", async (Guid id, ReasonBody body, ICommandHandler<CancelOrderCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelOrderCommand(id, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelRestaurantOrder").RequirePermission(RestaurantPermissions.OrdersCancel);
        r.MapPost("/orders/{id:guid}/dishes/{lineId:guid}/cancel", async (Guid id, Guid lineId, CancelDishBody body, ICommandHandler<CancelDishCommand, OrderDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelDishCommand(id, lineId, body.Quantity, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelDish").RequirePermission(RestaurantPermissions.OrdersCancel);
    }
    private static IResult SalesCsv(SalesReportDto r, string? part)
    {
        var name = $"restaurant-{part}-{r.From:yyyy-MM-dd}-{r.To:yyyy-MM-dd}.csv";
        static string Time(DateTimeOffset at) => $"{at.ToOffset(TimeSpan.FromHours(3)):yyyy-MM-dd HH:mm}";
        static string Quantity(decimal q) => q.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        static object?[] Row(SalesRowDto x) => [x.Name ?? x.Key, x.Bills, x.Net, x.Total];
        return part switch
        {
            "days" => CsvFile.Create(name, ["Business day", "Bills", "Net", "Total"], r.Days.Select(Row)),
            "waiters" => CsvFile.Create(name, ["Waiter", "Bills", "Net", "Total"], r.Waiters.Select(Row)),
            "dishes" => CsvFile.Create(name, ["Dish", "Amharic name", "Quantity", "Net"], r.Dishes.Select(d => new object?[] { d.Name, d.AmharicName, Quantity(d.Quantity), d.Net })),
            "cancelled" => CsvFile.Create(name, ["Cancelled at", "Order", "Dish", "Quantity", "Amount", "Reason", "By", "Cooked already", "After the bill"], r.Cancelled.Select(c =>
                new object?[] { Time(c.At), c.OrderNumber, c.Name, Quantity(c.Quantity), c.Amount, c.Reason, c.By, c.WasPrepared ? "Yes" : "No", c.AfterBill ? "Yes" : "No" })),
            "corrections" => CsvFile.Create(name, ["Kind", "At", "Bill", "Amount", "Reason", "By"], r.Corrections.Select(c =>
                new object?[] { c.Kind, Time(c.At), c.BillNumber, c.Amount, c.Reason, c.By })),
            _ => Results.Problem("Choose part=days, waiters, dishes, cancelled or corrections.", statusCode: StatusCodes.Status400BadRequest),
        };
    }

}

public sealed record FloorBody(IReadOnlyList<Room> Rooms);

public sealed record StationsBody(IReadOnlyList<Station> Stations);

public sealed record MenusBody(Guid? MenuId, IReadOnlyList<ServiceMenu>? ServiceMenus, IReadOnlyList<RoomMenu>? RoomMenus);

public sealed record GuestOrderingBody(bool Enabled);

public sealed record RefuseBody(string Reason);

public sealed record AskBody(Guid Id, GuestRequestKind Kind, int Guests, IReadOnlyList<DishInput>? Dishes);

public sealed record StoreBody(Guid? WarehouseId);

public sealed record RecipeBody(Guid CompanyId, decimal Yield, IReadOnlyList<Ingredient>? Ingredients);

public sealed record MenuBody(string Name, bool IsActive = true);

public sealed record ContentsBody(IReadOnlyList<MenuSection> Sections, IReadOnlyList<MenuLineInput> Lines);

public sealed record SoldOutBody(bool SoldOut);

public sealed record CloseShiftBody(decimal CountedCash, string? Remark);

public sealed record DishesBody(Guid Key, IReadOnlyList<DishInput> Dishes);

public sealed record TablesBody(IReadOnlyList<Guid> TableIds);

public sealed record MergeBody(Guid OtherId);

public sealed record WaiterBody(Guid WaiterId);

public sealed record ReasonBody(string Reason);

public sealed record CancelDishBody(decimal? Quantity, string Reason);

public sealed record TicketBody(TicketStatus Status);

public sealed record FiscalReceiptBody(string? Number);

/// <param name="Key">Made by the screen, so that a refund sent again is given once.</param>
public sealed record RefundBody(Guid Key, PaymentMethod Method, decimal Amount, string? TransactionNumber, string Reason);
