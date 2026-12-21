using Gebeta.Application;
using Gebeta.Documents.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Infrastructure.Persistence;
using Gebeta.Documents.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Documents.Infrastructure;

/// <summary>The Documentation Office (docs/modules/documents.md): letters that arrive and letters the company writes. Runs on Core alone.</summary>
public sealed class DocumentsModule : IErpModule
{
    public const string Id = "documents";

    public ModuleInfo Info { get; } = new(Id, "Documentation Office", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = [];
    public IReadOnlyList<Type> PermissionNames => [typeof(DocumentsPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        var connectionString = context.Configuration.GetConnectionString("Main")
            ?? throw new ModuleLoadException("Connection string 'Main' is missing.");

        services.AddDbContext<DocumentsDbContext>(options => DocumentsDbContext.Configure(options, connectionString));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<DocumentsDbContext>>(); // this module's records in /api/history
        services.AddScoped<LetterPrivacy>();
        services.AddScoped<IRecordPermissions>(sp => sp.GetRequiredService<LetterPrivacy>()); // who may open a letter's scans
        services.AddScoped<IPrivateRecords>(sp => sp.GetRequiredService<LetterPrivacy>());    // and its change history
        services.AddScoped<IDocumentsUnitOfWork>(sp => sp.GetRequiredService<DocumentsDbContext>());
        services.AddScoped<ILetterRepository, LetterRepository>();
        services.AddScoped<IOutgoingRepository, OutgoingRepository>();
        services.AddScoped<ISealRepository, SealRepository>();
        services.AddSingleton<ILetterPdf, Pdf.LetterPdf>();
        services.AddScoped<IDocumentsNumbers, DocumentsNumbers>();
        services.AddScoped<IModuleMigrator, DocumentsMigrator>();
        services.AddOutboxDispatcher<DocumentsDbContext>(Id, DocumentsDbContext.SchemaName);

        services.AddScoped<LetterAccess>();
        services.AddScoped<IRegisterRepository, RegisterRepository>();
        services.AddScoped<IAlertCondition, OverdueLettersCondition>();
        services.AddScoped<RegistersHandler>();
        services.AddScoped<IQueryHandler<FindLettersQuery, IReadOnlyList<FoundLetterDto>>>(sp => sp.GetRequiredService<RegistersHandler>());
        services.AddScoped<IQueryHandler<OverdueLettersQuery, IReadOnlyList<OverdueLetterDto>>>(sp => sp.GetRequiredService<RegistersHandler>());
        services.AddScoped<IQueryHandler<PrintRegisterQuery, IReadOnlyList<RegisterRowDto>>>(sp => sp.GetRequiredService<RegistersHandler>());
        services.AddScoped<SignatureHandler>();
        services.AddScoped<StampHandler>();
        services.AddScoped<OutgoingHandler>();
        services.AddScoped<LettersHandler>();
        services.AddScoped<ICommandHandler<RegisterLetterCommand, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<ICommandHandler<CorrectLetterCommand, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<ICommandHandler<DispatchLetterCommand, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<ICommandHandler<ForwardLetterCommand, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<ICommandHandler<LetterStepCommand, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<IQueryHandler<GetLetterQuery, IncomingLetterDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<IQueryHandler<ListLettersQuery, IncomingLetterPageDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<IQueryHandler<MyLettersQuery, IncomingLetterPageDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<IQueryHandler<RecipientChoicesQuery, RecipientChoicesDto>>(sp => sp.GetRequiredService<LettersHandler>());
        services.AddScoped<ICommandHandler<WriteOutgoingCommand, OutgoingLetterDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<ICommandHandler<CorrectOutgoingCommand, OutgoingLetterDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<ICommandHandler<OutgoingStepCommand, OutgoingLetterDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<GetOutgoingQuery, OutgoingLetterDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<ListOutgoingQuery, OutgoingLetterPageDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<MyOutgoingQuery, OutgoingLetterPageDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<AnswersQuery, IReadOnlyList<OutgoingLetterRowDto>>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<OutgoingPdfQuery, LetterFile>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<CheckLetterQuery, LetterCheckDto>>(sp => sp.GetRequiredService<OutgoingHandler>());
        services.AddScoped<IQueryHandler<GetSignatureQuery, SignatureDto>>(sp => sp.GetRequiredService<SignatureHandler>());
        services.AddScoped<IQueryHandler<SignaturePictureQuery, LetterFile>>(sp => sp.GetRequiredService<SignatureHandler>());
        services.AddScoped<ICommandHandler<SetSignatureCommand, SignatureDto>>(sp => sp.GetRequiredService<SignatureHandler>());
        services.AddScoped<ICommandHandler<RemoveSignatureCommand, SignatureDto>>(sp => sp.GetRequiredService<SignatureHandler>());
        services.AddScoped<IQueryHandler<ListStampsQuery, IReadOnlyList<StampDto>>>(sp => sp.GetRequiredService<StampHandler>());
        services.AddScoped<IQueryHandler<StampPictureQuery, LetterFile>>(sp => sp.GetRequiredService<StampHandler>());
        services.AddScoped<ICommandHandler<AddStampCommand, StampDto>>(sp => sp.GetRequiredService<StampHandler>());
        services.AddScoped<ICommandHandler<UpdateStampCommand, StampDto>>(sp => sp.GetRequiredService<StampHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => DocumentsEndpoints.Map(endpoints);
}
