using Gebeta.Application;
using Gebeta.Core.Application.Companies;
using Gebeta.Core.Contracts;
using Gebeta.Core.Application.Employees;
using Gebeta.Core.Application.Security;
using Gebeta.Core.Domain.Employees;
using Gebeta.Core.Application.Settings;
using Gebeta.Core.Domain.Settings;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Gebeta.Core.Domain.Companies;
using Gebeta.Core.Domain.Security;
using Gebeta.Core.Infrastructure.Persistence;
using Gebeta.Core.Presentation;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Core.Infrastructure;

/// <summary>
/// Core (Platform): the only required module. This class is the module's composition root:
/// it wires Domain, Application, Infrastructure and Presentation together.
/// </summary>
public sealed class CoreModule : IErpModule
{
    public const string Id = ModuleLoader.CoreModuleId;
    public const string ConnectionStringName = "Main";

    public ModuleInfo Info { get; } = new(Id, "Core", new Version(0, 2, 0));
    public IReadOnlyList<string> Requires { get; } = [];
    public IReadOnlyList<string> Enhances { get; } = [];
    public IReadOnlyList<Type> PermissionNames => [typeof(CorePermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddSingleton(TimeProvider.System);

        services.AddDbContext<CoreDbContext>((sp, options) => ConfigureDbContext(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddDbContext<FilesDbContext>((sp, options) =>
        {
            var institution = sp.GetRequiredService<ICurrentInstitution>().Required;
            FilesDbContext.Configure(options, FilesDbContext.ConnectionString(institution.FilesConnection, institution.MainConnection));
        });
        services.AddScoped<Gebeta.Core.Domain.Attachments.IFileStore, FileStore>();
        services.AddScoped<Gebeta.Application.IFileVault, FileVault>();
        services.AddScoped<FileMove>();
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<CoreDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.CoreRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<ICoreUnitOfWork>(sp => sp.GetRequiredService<CoreDbContext>());
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();

        var security = new SecurityOptions();
        context.Configuration.GetSection(SecurityOptions.Section).Bind(security);
        services.AddSingleton(security);
        var userLimits = new UserLimitOptions();
        context.Configuration.GetSection(UserLimitOptions.Section).Bind(userLimits);
        services.AddSingleton(userLimits);
        services.AddScoped<UserLimits>();
        services.AddScoped<IQueryHandler<UserLimitsQuery, IReadOnlyList<UserLimitDto>>>(sp => sp.GetRequiredService<UserLimits>());
        services.AddScoped<UserContext>();
        services.AddScoped<IPermissionChecker>(sp => sp.GetRequiredService<UserContext>());
        services.AddScoped<ICompanyAccess>(sp => sp.GetRequiredService<UserContext>());
        services.AddScoped<ICurrentEmployee>(sp => sp.GetRequiredService<UserContext>());

        // Shared services every module uses: company facts, number patterns, gap-free numbering.
        services.AddScoped<INamingSeriesRepository, NamingSeriesRepository>();
        services.AddScoped<IHolidayRepository, HolidayRepository>();
        services.AddScoped<ICompanyDirectory, CompanyDirectory>();
        services.AddScoped<INamingSeriesSettings, NamingSeriesSettings>();
        services.AddScoped<DocumentNumbering>();
        services.AddScoped<ICoreNumbers, CoreNumbers>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<Gebeta.Core.Domain.Parties.IPartyRepository, PartyRepository>();
        services.AddScoped<Gebeta.Core.Domain.Items.IItemRepository, ItemRepository>();
        services.AddScoped<Gebeta.Core.Domain.CostCenters.ICostCenterRepository, CostCenterRepository>();
        services.AddScoped<Gebeta.Core.Domain.Attachments.IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<Gebeta.Core.Application.Attachments.AttachmentHandler>();
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Attachments.AddAttachmentCommand, AttachmentDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Attachments.AttachmentHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Attachments.RemoveAttachmentCommand, AttachmentDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Attachments.AttachmentHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Attachments.ListAttachmentsQuery, IReadOnlyList<AttachmentDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Attachments.AttachmentHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Attachments.GetAttachmentFileQuery, Gebeta.Core.Application.Attachments.AttachmentFile>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Attachments.AttachmentHandler>());
        services.AddScoped<Gebeta.Core.Domain.Notes.INoteRepository, NoteRepository>();
        services.AddScoped<Gebeta.Core.Domain.Printing.IPrintDesignRepository, PrintDesignRepository>();
        services.AddScoped<Gebeta.Core.Application.Printing.PrintDesignHandler>();
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Printing.ListPrintDesignsQuery, IReadOnlyList<PrintDesignDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Printing.PrintDesignHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Printing.GetPrintDesignQuery, PrintDesignDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Printing.PrintDesignHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Printing.CreatePrintDesignCommand, PrintDesignDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Printing.PrintDesignHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Printing.UpdatePrintDesignCommand, PrintDesignDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Printing.PrintDesignHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Printing.DeletePrintDesignCommand, PrintDesignDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Printing.PrintDesignHandler>());
        services.AddScoped<Gebeta.Core.Application.Notes.NoteHandler>();
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Notes.WriteNoteCommand, NoteDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notes.NoteHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Notes.ListNotesQuery, IReadOnlyList<NoteDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notes.NoteHandler>());
        services.AddScoped<Gebeta.Core.Domain.Notifications.INotificationRepository, NotificationRepository>();
        services.AddScoped<INotifier, Persistence.CoreNotifier>(); // any module's way to put a message in a user's inbox
        services.AddScoped<Gebeta.Core.Application.Notifications.NotificationHandler>();
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Notifications.ListMyNotificationsQuery, NotificationPageDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notifications.NotificationHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Notifications.CountMyUnreadQuery, UnreadCountDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notifications.NotificationHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Notifications.MarkNotificationReadCommand, NotificationDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notifications.NotificationHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Notifications.MarkAllNotificationsReadCommand, UnreadCountDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Notifications.NotificationHandler>());
        services.AddScoped<Gebeta.Core.Domain.Alerts.IAlertRuleRepository, AlertRuleRepository>();
        services.AddScoped<Gebeta.Core.Application.Alerts.AlertRunner>();
        services.AddScoped<Gebeta.Core.Application.Alerts.AlertRuleHandler>();
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Alerts.ListAlertConditionsQuery, IReadOnlyList<AlertConditionDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Alerts.ListAlertRulesQuery, IReadOnlyList<AlertRuleDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Alerts.CreateAlertRuleCommand, AlertRuleDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Alerts.UpdateAlertRuleCommand, AlertRuleDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Alerts.SetAlertRuleEnabledCommand, AlertRuleDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Alerts.DeleteAlertRuleCommand, AlertRuleDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Alerts.RunAlertRuleCommand, AlertRunDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Alerts.AlertRuleHandler>());
        var alertOptions = new AlertOptions();
        context.Configuration.GetSection(AlertOptions.Section).Bind(alertOptions);
        services.AddSingleton(alertOptions);
        services.AddHostedService<AlertScheduler>(); // the daily run of alert rules
        services.AddScoped<Gebeta.Core.Application.CostCenters.CostCenterHandler>();
        services.AddScoped<ICostCenterDirectory>(sp => sp.GetRequiredService<Gebeta.Core.Application.CostCenters.CostCenterHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.CostCenters.CreateCostCenterCommand, CostCenterDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.CostCenters.CostCenterHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.CostCenters.UpdateCostCenterCommand, CostCenterDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.CostCenters.CostCenterHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.CostCenters.ListCostCentersQuery, IReadOnlyList<CostCenterDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.CostCenters.CostCenterHandler>());
        services.AddScoped<Gebeta.Core.Domain.Departments.IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<Gebeta.Core.Application.Departments.CompanyUsers>();
        services.AddScoped<ICompanyUsers>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.CompanyUsers>());
        services.AddScoped<Gebeta.Core.Application.Departments.DepartmentHandler>();
        services.AddScoped<IDepartmentDirectory>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.DepartmentHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Departments.CreateDepartmentCommand, DepartmentDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.DepartmentHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Departments.UpdateDepartmentCommand, DepartmentDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.DepartmentHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Departments.ListDepartmentsQuery, IReadOnlyList<DepartmentDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.DepartmentHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Departments.ListLeadersQuery, IReadOnlyList<CompanyUser>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Departments.DepartmentHandler>());
        services.AddScoped<Gebeta.Core.Application.Items.ItemHandler>();
        services.AddScoped<IItemDirectory>(sp => sp.GetRequiredService<Gebeta.Core.Application.Items.ItemHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Items.CreateItemCommand, ItemDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Items.ItemHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Items.UpdateItemCommand, ItemDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Items.ItemHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Items.ListItemsQuery, IReadOnlyList<ItemDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Items.ItemHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Items.GetItemQuery, ItemDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Items.ItemHandler>());
        services.AddScoped<Gebeta.Core.Application.Parties.PartyHandler>();
        services.AddScoped<IPartyDirectory>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.PartyHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Parties.CreatePartyCommand, PartyDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.PartyHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Parties.ListPartiesQuery, IReadOnlyList<PartyDto>>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.PartyHandler>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Parties.GetPartyQuery, PartyDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.PartyHandler>());
        services.AddScoped<ICommandHandler<Gebeta.Core.Application.Parties.UpdatePartyCommand, PartyDto>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.PartyHandler>());
        services.AddScoped<IHolidayCalendar, Gebeta.Core.Application.Settings.HolidayCalendar>(); // holidays for overtime and leave
        services.AddScoped<Gebeta.Core.Application.Parties.CustomerCredit>();
        services.AddScoped<ICustomerCredit>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.CustomerCredit>());
        services.AddScoped<IQueryHandler<Gebeta.Core.Application.Parties.GetCustomerCreditQuery, CreditCheck>>(sp => sp.GetRequiredService<Gebeta.Core.Application.Parties.CustomerCredit>());
        services.AddScoped<EmployeeDirectory>();
        services.AddScoped<IEmployeeDirectory>(sp => sp.GetRequiredService<EmployeeDirectory>());
        services.AddScoped<IEmployeeList>(sp => sp.GetRequiredService<EmployeeDirectory>());
        services.AddScoped<EmployeeHandler>();
        services.AddScoped<ICommandHandler<CreateEmployeeCommand, EmployeeDto>>(sp => sp.GetRequiredService<EmployeeHandler>());
        services.AddScoped<IQueryHandler<ListEmployeesQuery, IReadOnlyList<EmployeeDto>>>(sp => sp.GetRequiredService<EmployeeHandler>());
        services.AddScoped<IQueryHandler<GetEmployeeQuery, EmployeeDto>>(sp => sp.GetRequiredService<EmployeeHandler>());
        services.AddScoped<ICommandHandler<UpdateEmployeeCommand, EmployeeDto>>(sp => sp.GetRequiredService<EmployeeHandler>());
        services.AddScoped<ICommandHandler<SetEmployeeLeavingCommand, EmployeeDto>>(sp => sp.GetRequiredService<EmployeeHandler>());
        services.AddScoped<IModuleMigrator, CoreMigrator>();
        services.AddOutboxDispatcher<CoreDbContext>(Id, CoreDbContext.SchemaName);
        services.AddIntegrationEventConsumer<EmployeeLeavingRequested, Gebeta.Core.Application.Employees.EmployeeLeavingRequestedConsumer, CoreDbContext>(Id); // HR separations
        services.AddHealthChecks().AddCheck<CoreDatabaseHealthCheck>("core-database").AddCheck<FilesDatabaseHealthCheck>("files-database");

        services.AddScoped<ICommandHandler<CreateCompanyCommand, CompanyDto>, CreateCompanyHandler>();
        services.AddScoped<IQueryHandler<ListCompaniesQuery, IReadOnlyList<CompanyDto>>, ListCompaniesHandler>();
        services.AddScoped<IQueryHandler<GetCompanyQuery, CompanyDto>, GetCompanyHandler>();
        services.AddScoped<ICommandHandler<UpdateCompanyCommand, CompanyDto>, UpdateCompanyHandler>();

        services.AddScoped<GetMeHandler>();
        services.AddScoped<IQueryHandler<GetMeQuery, MeDto>>(sp => sp.GetRequiredService<GetMeHandler>());
        services.AddScoped<ICommandHandler<UpdateMyPreferencesCommand, MeDto>, UpdateMyPreferencesHandler>();
        services.AddScoped<IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>>, ListUsersHandler>();
        services.AddScoped<UserRoleHandler>();
        services.AddScoped<ICommandHandler<AssignRoleCommand, UserDto>>(sp => sp.GetRequiredService<UserRoleHandler>());
        services.AddScoped<ICommandHandler<RemoveRoleCommand, UserDto>>(sp => sp.GetRequiredService<UserRoleHandler>());
        services.AddScoped<ICommandHandler<InviteUserCommand, UserDto>, InviteUserHandler>();
        services.AddScoped<ICommandHandler<LinkUserEmployeeCommand, UserDto>, LinkUserEmployeeHandler>();
        services.AddScoped<ICommandHandler<SetUserActiveCommand, UserDto>>(sp => sp.GetRequiredService<UserRoleHandler>());
        services.AddScoped<CompanyAccessHandler>();
        services.AddScoped<ICommandHandler<GrantCompanyAccessCommand, UserDto>>(sp => sp.GetRequiredService<CompanyAccessHandler>());
        services.AddScoped<ICommandHandler<RevokeCompanyAccessCommand, UserDto>>(sp => sp.GetRequiredService<CompanyAccessHandler>());
        services.AddScoped<IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>>, ListRolesHandler>();
        services.AddScoped<RoleHandler>();
        services.AddScoped<ICommandHandler<CreateRoleCommand, RoleDto>>(sp => sp.GetRequiredService<RoleHandler>());
        services.AddScoped<ICommandHandler<UpdateRoleCommand, RoleDto>>(sp => sp.GetRequiredService<RoleHandler>());
        services.AddScoped<ICommandHandler<DeleteRoleCommand, bool>>(sp => sp.GetRequiredService<RoleHandler>());
        services.AddScoped<IQueryHandler<ListPermissionsQuery, IReadOnlyList<string>>, ListPermissionsHandler>();

        services.AddScoped<NamingSeriesHandler>();
        services.AddScoped<IQueryHandler<ListNamingSeriesQuery, IReadOnlyList<NamingSeriesDto>>>(sp => sp.GetRequiredService<NamingSeriesHandler>());
        services.AddScoped<ICommandHandler<SetNamingSeriesCommand, NamingSeriesDto>>(sp => sp.GetRequiredService<NamingSeriesHandler>());
        services.AddScoped<HolidayHandler>();
        services.AddScoped<IQueryHandler<ListHolidaysQuery, IReadOnlyList<HolidayDto>>>(sp => sp.GetRequiredService<HolidayHandler>());
        services.AddScoped<ICommandHandler<AddHolidayCommand, HolidayDto>>(sp => sp.GetRequiredService<HolidayHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => CoreEndpoints.Map(endpoints);

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(CoreDbContext.MigrationsHistoryTable, CoreDbContext.SchemaName))
            .UseSnakeCaseNamingConvention();
}
