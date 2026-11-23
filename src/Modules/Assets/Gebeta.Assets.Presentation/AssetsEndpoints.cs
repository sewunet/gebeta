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
            .WithName("CreateAssetCategory").RequirePermission(AssetsPermissions.Manage);
        a.MapPut("/categories/{id:guid}", async (Guid id, CategoryInput body, ICommandHandler<UpdateCategoryCommand, AssetCategoryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateCategoryCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAssetCategory").RequirePermission(AssetsPermissions.Manage);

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
            .WithName("CreateAsset").RequirePermission(AssetsPermissions.Manage);
        a.MapPost("/assets/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitAssetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitAsset").RequirePermission(AssetsPermissions.Manage);
        a.MapPost("/assets/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAssetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAsset").RequirePermission(AssetsPermissions.Manage);
        a.MapPost("/assets/{id:guid}/dispose", async (Guid id, DisposeBody body, ICommandHandler<DisposeAssetCommand, AssetDto> h, CancellationToken ct) =>
                (await h.Handle(new DisposeAssetCommand(id, body.Date, body.Method, body.Proceeds ?? 0m, body.ProceedsAccountCode, body.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DisposeAsset").RequirePermission(AssetsPermissions.Post);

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
            .WithName("CancelDepreciation").RequirePermission(AssetsPermissions.Post);
    }
}

public sealed record DisposeBody(DateOnly Date, DisposalMethod Method, decimal? Proceeds, string? ProceedsAccountCode, string? Reason);

public sealed record CancelRunBody(string? Reason);
