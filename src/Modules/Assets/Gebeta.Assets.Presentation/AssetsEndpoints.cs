using Gebeta.Application;
using Gebeta.Assets.Application;
using Gebeta.Assets.Contracts;
using Gebeta.Assets.Domain;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Assets.Presentation;

public static class AssetsEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var a = endpoints.MapGroup("/api/assets").WithTags("Assets");

        a.MapGet("/categories", async (Guid companyId, IQueryHandler<ListCategoriesQuery, IReadOnlyList<AssetCategoryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListCategoriesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAssetCategories").RequirePermission(AssetsPermissions.Read);
        a.MapPost("/categories", async (CreateCategoryCommand command, ICommandHandler<CreateCategoryCommand, AssetCategoryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateAssetCategory").RequirePermission(AssetsPermissions.Create);
        a.MapPut("/categories/{id:guid}", async (Guid id, CategoryInput body, ICommandHandler<UpdateCategoryCommand, AssetCategoryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateCategoryCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAssetCategory").RequirePermission(AssetsPermissions.Edit);

        a.MapGet("/register", async (Guid companyId, IQueryHandler<AssetRegisterQuery, AssetRegisterDto> h, CancellationToken ct) =>
                (await h.Handle(new AssetRegisterQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssetRegister").RequirePermission(AssetsPermissions.Read);
        a.MapGet("/assets", async (Guid companyId, IQueryHandler<ListAssetsQuery, IReadOnlyList<AssetDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAssetsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAssets").RequirePermission(AssetsPermissions.Read);
        a.MapGet("/assets/{id:guid}", async (Guid id, IQueryHandler<GetAssetQuery, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAssetQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetAsset").RequirePermission(AssetsPermissions.Read);
        a.MapPost("/assets", async (CreateAssetCommand command, ICommandHandler<CreateAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateAsset").RequirePermission(AssetsPermissions.Create);
        a.MapPut("/assets/{id:guid}", async (Guid id, CreateAssetCommand body, ICommandHandler<UpdateAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAssetCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAsset").RequirePermission(AssetsPermissions.Create);
        a.MapDelete("/assets/{id:guid}", async (Guid id, ICommandHandler<DeleteAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAssetCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteAsset").RequirePermission(AssetsPermissions.Create);
        a.MapPost("/assets/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitAssetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitAsset").RequirePermission(AssetsPermissions.Submit);
        a.MapPost("/assets/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAssetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAsset").RequirePermission(AssetsPermissions.Cancel);
        a.MapPost("/assets/{id:guid}/dispose", async (Guid id, DisposeBody body, ICommandHandler<DisposeAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new DisposeAssetCommand(id, body.Date, body.Method, body.Proceeds ?? 0m, body.ProceedsAccountCode, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DisposeAsset").RequirePermission(AssetsPermissions.Post);

        // Moves between locations or custodians, and loans to sister companies or outside parties.
        a.MapPost("/assets/{id:guid}/transfer", async (Guid id, TransferBody body, ICommandHandler<TransferAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new TransferAssetCommand(id, body.Date, body.Location, body.Custodian, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TransferAsset").RequirePermission(AssetsPermissions.Edit);
        a.MapGet("/assets/{id:guid}/movements", async (Guid id, IQueryHandler<AssetMovementsQuery, AssetMovementsDto> h, CancellationToken ct) =>
                (await h.Handle(new AssetMovementsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssetMovements").RequirePermission(AssetsPermissions.Read);
        a.MapGet("/loans", async (Guid companyId, IQueryHandler<ListLoansQuery, IReadOnlyList<AssetLoanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLoansQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAssetLoans").RequirePermission(AssetsPermissions.Read);
        a.MapPost("/loans", async (LendAssetCommand command, ICommandHandler<LendAssetCommand, AssetLoanDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("LendAsset").RequirePermission(AssetsPermissions.Create);
        a.MapPost("/loans/{id:guid}/return", async (Guid id, ReturnBody body, ICommandHandler<ReturnAssetCommand, AssetLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new ReturnAssetCommand(id, body.Date, body.Condition), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReturnAsset").RequirePermission(AssetsPermissions.Edit);
        a.MapPost("/loans/{id:guid}/cancel", async (Guid id, CancelRunBody body, ICommandHandler<CancelLoanCommand, AssetLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLoanCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAssetLoan").RequirePermission(AssetsPermissions.Cancel);

        // Monthly depreciation: preview, post (in order), cancel the latest.
        a.MapGet("/depreciation", async (Guid companyId, IQueryHandler<ListDepreciationRunsQuery, IReadOnlyList<DepreciationRunDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDepreciationRunsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListDepreciationRuns").RequirePermission(AssetsPermissions.Read);
        a.MapGet("/depreciation/preview", async (Guid companyId, DateOnly date, IQueryHandler<PreviewDepreciationQuery, DepreciationRunDto> h, CancellationToken ct) =>
                (await h.Handle(new PreviewDepreciationQuery(companyId, date), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewDepreciation").RequirePermission(AssetsPermissions.Read);
        a.MapPost("/depreciation", async (PostDepreciationCommand command, ICommandHandler<PostDepreciationCommand, DepreciationRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PostDepreciation").RequirePermission(AssetsPermissions.Post);
        a.MapPost("/depreciation/{id:guid}/cancel", async (Guid id, CancelRunBody body, ICommandHandler<CancelDepreciationCommand, DepreciationRunDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelDepreciationCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelDepreciation").RequirePermission(AssetsPermissions.DepreciationCancel);
    }
}

public sealed record DisposeBody(DateOnly Date, DisposalMethod Method, decimal? Proceeds, string? ProceedsAccountCode, string? Reason);

public sealed record CancelRunBody(string? Reason);

public sealed record TransferBody(DateOnly Date, string? Location, string? Custodian, string? Reason);

public sealed record ReturnBody(DateOnly Date, string? Condition);
