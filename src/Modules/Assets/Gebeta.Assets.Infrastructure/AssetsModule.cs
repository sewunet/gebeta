using Gebeta.Application;
using Gebeta.Assets.Application;
using Gebeta.Assets.Contracts;
using Gebeta.Assets.Domain;
using Gebeta.Assets.Infrastructure.Persistence;
using Gebeta.Assets.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Assets.Infrastructure;

/// <summary>
/// Fixed assets (docs/modules/assets.md): categories, the register, monthly depreciation and disposal. Runs on Core alone; with Accounting
/// installed, depreciation runs and disposals are posted to the general ledger (<see cref="AssetJournalRequested"/>).
/// </summary>
public sealed class AssetsModule : IErpModule
{
    public const string Id = "assets";

    public ModuleInfo Info { get; } = new(Id, "Assets", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["accounting"];
    public IReadOnlyList<Type> PermissionNames => [typeof(AssetsPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<AssetsDbContext>((sp, options) => AssetsDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<AssetsDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, AssetsRecordPermissions>(); // which permission guards an asset, for its attachments
        services.AddScoped<IAssetsUnitOfWork>(sp => sp.GetRequiredService<AssetsDbContext>());
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<IAssetsNumbers, AssetsNumbers>();
        services.AddScoped<IModuleMigrator, AssetsMigrator>();
        services.AddOutboxDispatcher<AssetsDbContext>(Id, AssetsDbContext.SchemaName);

        services.AddScoped<AssetsHandler>();
        services.AddScoped<ICommandHandler<CreateCategoryCommand, AssetCategoryDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<UpdateCategoryCommand, AssetCategoryDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<ListCategoriesQuery, IReadOnlyList<AssetCategoryDto>>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<CreateAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<SubmitAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<UpdateAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<DeleteAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<CancelAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<GetAssetQuery, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<ListAssetsQuery, IReadOnlyList<AssetDto>>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<AssetRegisterQuery, AssetRegisterDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<DisposeAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<PreviewDepreciationQuery, DepreciationRunDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<PostDepreciationCommand, DepreciationRunDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<CancelDepreciationCommand, DepreciationRunDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<ListDepreciationRunsQuery, IReadOnlyList<DepreciationRunDto>>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<TransferAssetCommand, AssetDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<AssetMovementsQuery, AssetMovementsDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<LendAssetCommand, AssetLoanDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<ReturnAssetCommand, AssetLoanDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<ICommandHandler<CancelLoanCommand, AssetLoanDto>>(sp => sp.GetRequiredService<AssetsHandler>());
        services.AddScoped<IQueryHandler<ListLoansQuery, IReadOnlyList<AssetLoanDto>>>(sp => sp.GetRequiredService<AssetsHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => AssetsEndpoints.Map(endpoints);
}
