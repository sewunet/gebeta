using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Core.Infrastructure.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("app_user"); // "user" is reserved in PostgreSQL
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.ExternalId).HasMaxLength(100); // empty for invited users until their first sign-in
        builder.Ignore(u => u.IsInvited);
        builder.HasIndex(u => u.EmployeeId).IsUnique(); // one user per employee
        builder.HasIndex(u => u.ExternalId).IsUnique();
        builder.Property(u => u.Username).HasMaxLength(140).IsRequired();
        builder.HasIndex(u => u.Username).IsUnique();
        builder.Property(u => u.Email).HasMaxLength(254);
        builder.Property(u => u.FullName).HasMaxLength(140);
        builder.Property(u => u.Language).HasMaxLength(5).IsRequired();
        builder.Property(u => u.Calendar).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(u => u.CreatedBy).HasMaxLength(140);
        builder.Property(u => u.ModifiedBy).HasMaxLength(140);

        // Role assignments as a uuid[] column: small, read with the user on every request.
        builder.Property<List<Guid>>("_roleIds").HasColumnName("role_ids").IsRequired();
        builder.Ignore(u => u.RoleIds);
        builder.Property<List<Guid>>("_companyIds").HasColumnName("company_ids").IsRequired();
        builder.Ignore(u => u.CompanyIds);
        builder.Ignore(u => u.DomainEvents);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("role");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).HasMaxLength(80).IsRequired();
        builder.HasIndex(r => r.Name).IsUnique();
        builder.Property(r => r.Description).HasMaxLength(500);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);

        builder.Property<List<string>>("_permissions").HasColumnName("permissions").IsRequired();
        builder.Ignore(r => r.Permissions);
        builder.Ignore(r => r.IsFullAccess);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class UserRepository(CoreDbContext db) : IUserRepository
{
    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByExternalIdAsync(string externalId, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.ExternalId == externalId, cancellationToken);

    public Task<User?> GetInvitedAsync(string username, CancellationToken cancellationToken)
    {
        var name = username.Trim().ToLowerInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.ExternalId == null && u.Username == name, cancellationToken);
    }

    public async Task<User?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users.FromSqlInterpolated($"SELECT * FROM core.app_user WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (user is not null)
        {
            await db.Entry(user).ReloadAsync(cancellationToken).ConfigureAwait(false); // a copy tracked earlier in the request may be stale
        }

        return user;
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        var name = username.Trim().ToLowerInvariant();
        return db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == name, cancellationToken);
    }

    public Task<User?> GetByEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.EmployeeId == employeeId, cancellationToken);

    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken)
    {
        var name = username.Trim().ToLowerInvariant();
        return db.Users.AnyAsync(u => u.Username == name, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().OrderBy(u => u.Username).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(User user) => db.Users.Add(user);

    public async Task<User> AddOrGetExistingAsync(User user, CancellationToken cancellationToken)
    {
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return user;
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(user).State = EntityState.Detached; // lost the race: use the row the other request inserted
            return await db.Users.FirstAsync(u => u.ExternalId == user.ExternalId, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class RoleRepository(CoreDbContext db) : IRoleRepository
{
    public Task<Role?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> GetByNameAsync(string name, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(r => r.Name == name, cancellationToken);

    public async Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken) =>
        await db.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Role>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.Roles.AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Role?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await db.Roles.FromSqlInterpolated($"SELECT * FROM core.role WHERE id = {id} FOR UPDATE").FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (role is not null)
        {
            await db.Entry(role).ReloadAsync(cancellationToken).ConfigureAwait(false);
        }

        return role;
    }

    public void Add(Role role) => db.Roles.Add(role);

    public void Remove(Role role) => db.Roles.Remove(role);
}

/// <summary>Creates Gebeta's system roles if they are missing. Safe to run on every migration.</summary>
internal static class CoreSeed
{
    /// <summary>Permissions once given to a system role and since taken away: the Sales Officer's whole of Selling became a list, so selling beyond stock is a decision for the credit controller.</summary>
    private static readonly (string Role, string Permission)[] RevokedFromSystemRoles = [("Sales Officer", "selling.*")];

    private static readonly (string Name, string Description, string[] Permissions)[] SystemRoles =
    [
        (Role.SystemManager, "Full access to every module. Give to very few people.", ["*"]),
        ("Core Administrator", "Manages companies, users and roles.", ["core.*"]),
        ("Core Viewer", "Reads companies, users, roles, naming series and holidays.",
            [CorePermissions.CompaniesRead, CorePermissions.UsersRead, CorePermissions.RolesRead, CorePermissions.NamingSeriesRead, CorePermissions.HolidaysRead,
             CorePermissions.EmployeesRead, CorePermissions.AttachmentsRead]),
        ("Cashier", "Records cash receipts, payments and transfers; requests petty cash.",
            ["cash.cashiers.read", "cash.transactions.create", "cash.petty-cash.request", CorePermissions.CompaniesRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Cash Manager", "Manages cashiers and settings; approves petty cash.", ["cash.*", CorePermissions.CompaniesRead, CorePermissions.EmployeesRead, CorePermissions.CostCentersRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Accountant", "Keeps the books: chart of accounts, journals and financial reports.",
            ["accounting.*", "buying.lc.read", "buying.lc.create", "buying.lc.edit", "buying.lc.cancel", "hr.claims.read", "hr.claims.pay", "hr.separations.read", "hr.separations.clear", "stock.reports.read", "buying.orders.read", "buying.agreements.read", "selling.orders.read", CorePermissions.CompaniesRead, CorePermissions.EmployeesRead, CorePermissions.PartiesRead, CorePermissions.PartiesCreate, CorePermissions.PartiesEdit,
             CorePermissions.ItemsRead, CorePermissions.CostCentersRead, CorePermissions.CostCentersCreate, CorePermissions.CostCentersEdit, CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Store Keeper", "Keeps stock: items, warehouses, stock entries and stock reports.",
            ["stock.*", "hr.separations.read", "hr.separations.clear", "buying.orders.read", "buying.agreements.read", "selling.orders.read", CorePermissions.CompaniesRead, CorePermissions.ItemsRead, CorePermissions.ItemsCreate, CorePermissions.ItemsEdit, CorePermissions.PartiesRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Sales Officer", "Takes and follows sales orders from customers.",
            ["selling.orders.read", "selling.orders.create", "selling.orders.submit", "selling.orders.cancel", "selling.quotations.read", "selling.quotations.create", "selling.quotations.edit", "selling.quotations.cancel", "selling.prices.read",
             "selling.guarantees.read", "selling.guarantees.create", "selling.guarantees.edit", "stock.warehouses.read", "stock.reports.read", CorePermissions.CompaniesRead, CorePermissions.ItemsRead, CorePermissions.PartiesRead,
             CorePermissions.PartiesCreate, CorePermissions.PartiesEdit, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Sales Manager", "Leads the sales team: sets minimum margins and approves quotations and tender bids under them, keeps prices and guarantees.",
            ["selling.orders.read", "selling.orders.create", "selling.orders.submit", "selling.orders.cancel", "selling.quotations.read", "selling.quotations.create", "selling.quotations.edit", "selling.quotations.cancel", "selling.prices.read",
             "selling.prices.create", "selling.prices.edit", "selling.margins.edit", "selling.margins.approve", "selling.guarantees.read", "selling.guarantees.create", "selling.guarantees.edit",
             "stock.warehouses.read", "stock.reports.read", CorePermissions.CompaniesRead, CorePermissions.ItemsRead, CorePermissions.PartiesRead,
             CorePermissions.PartiesCreate, CorePermissions.PartiesEdit, CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Credit Controller", "Sets customers' credit limits and approves sales orders and invoices over them.",
            ["selling.orders.read", "selling.orders.overcommit", "accounting.invoices.read", "accounting.reports.read", CorePermissions.CompaniesRead, CorePermissions.PartiesRead, CorePermissions.PartiesCreate, CorePermissions.PartiesEdit,
             CorePermissions.CreditControl]),
        ("Purchaser", "Raises and follows purchase orders to suppliers.",
            ["buying.*", "stock.warehouses.read", CorePermissions.CompaniesRead, CorePermissions.ItemsRead, CorePermissions.PartiesRead, CorePermissions.PartiesCreate, CorePermissions.PartiesEdit, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Asset Accountant", "Keeps the fixed asset register, posts monthly depreciation and disposes of assets.",
            ["assets.*", "accounting.accounts.read", "accounting.reports.read", CorePermissions.CompaniesRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Fleet Manager", "Keeps the vehicles, their papers and the drivers, approves trips, and records and posts fuel and repairs.",
            ["fleet.*", "accounting.accounts.read", CorePermissions.CompaniesRead, CorePermissions.EmployeesRead, CorePermissions.HistoryRead, CorePermissions.AttachmentsRead,
             CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Fleet Clerk", "Requests trips and records their return, and enters fuel fills and repairs for the fleet manager to submit.",
            ["fleet.vehicles.read", "fleet.drivers.read", "fleet.trips.read", "fleet.trips.create", "fleet.trips.edit", "fleet.fuel.read", "fleet.fuel.create",
             "fleet.services.read", "fleet.services.create", "fleet.incidents.read", "fleet.incidents.create", CorePermissions.CompaniesRead, CorePermissions.AttachmentsRead,
             CorePermissions.AttachmentsCreate]),
        ("Savings and Loans Manager", "Runs a SACCO or microfinance institution: members, products, loan approval and payout, interest runs, provisioning and write-offs.",
            ["microfinance.*", "accounting.accounts.read", "accounting.reports.read", CorePermissions.CompaniesRead, CorePermissions.CostCentersRead, CorePermissions.EmployeesRead,
             CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Loan Officer", "Registers members, takes loan applications with their guarantors, appraises them and records the signed agreements, follows up repayments from the collection sheet and the text-message reminders, and records each follow-up on a late loan; does not approve or pay out.",
            ["microfinance.members.read", "microfinance.members.create", "microfinance.members.edit", "microfinance.products.read", "microfinance.savings.read",
             "microfinance.loans.read", "microfinance.loans.create", "microfinance.loans.appraise", "microfinance.collections.record", "microfinance.reports.read", "microfinance.reminders.send", CorePermissions.CompaniesRead, CorePermissions.CostCentersRead,
             CorePermissions.EmployeesRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate]),
        ("Teller", "Takes deposits and withdrawals, loan repayments and recoveries, and share purchases over the counter, and opens savings accounts.",
            ["microfinance.members.read", "microfinance.products.read", "microfinance.savings.read", "microfinance.savings.open", "microfinance.savings.transact",
             "microfinance.loans.read", "microfinance.loans.repay", "microfinance.shares.transact", CorePermissions.CompaniesRead, CorePermissions.AttachmentsRead]),
        ("Restaurant Manager", "Runs restaurants, cafés and bars: outlets, tables, kitchen stations, menus and prices.",
            ["restaurant.*", CorePermissions.CompaniesRead, CorePermissions.PartiesRead, CorePermissions.ItemsRead, CorePermissions.ItemsCreate, CorePermissions.ItemsEdit, CorePermissions.HistoryRead]),
        ("Restaurant Cashier", "Opens and closes their cashier shift, takes payment, and works on every order of the restaurant; discounts and refunds are the manager's.",
            ["restaurant.setup.read", "restaurant.menus.sold-out", "restaurant.orders.read", "restaurant.orders.take", "restaurant.orders.manage", "restaurant.orders.cancel",
             "restaurant.bills.take", "restaurant.shifts.operate", CorePermissions.CompaniesRead, CorePermissions.PartiesRead]),
        ("Kitchen Staff", "Sees the tickets of the kitchen, bar or coffee station, moves them on, and marks dishes sold out.",
            ["restaurant.setup.read", "restaurant.kitchen.work", "restaurant.menus.sold-out", CorePermissions.CompaniesRead]),
        ("Waiter", "Takes orders at the tables and works on their own.",
            ["restaurant.setup.read", "restaurant.orders.read", "restaurant.orders.take", CorePermissions.CompaniesRead]),
        ("Production Officer", "Keeps workstations and bills of materials, and plans production.",
            ["manufacturing.*", "stock.warehouses.read", "stock.reports.read", CorePermissions.CompaniesRead, CorePermissions.ItemsRead, CorePermissions.ItemsCreate, CorePermissions.ItemsEdit,
             CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Machine Operator", "Logs time on job cards and raises maintenance requests on the shop floor.",
            ["manufacturing.job-cards.read", "manufacturing.job-cards.log", "manufacturing.maintenance.read", "manufacturing.maintenance.request", CorePermissions.CompaniesRead]),
        ("Maintenance Supervisor", "Runs maintenance: assigns technicians, issues spare parts and completes requests.",
            ["manufacturing.maintenance.*", "manufacturing.workstations.read", "stock.warehouses.read", "stock.reports.read", CorePermissions.CompaniesRead,
             CorePermissions.EmployeesRead, CorePermissions.ItemsRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Employee", "Self-service: sees their own payslips and leave, applies for leave for themselves, writes letters and works on those sent to them.",
            ["payroll.self.read", "hr.self.read", "hr.self.apply", "documents.letters.work", CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Letter Signatory", "Signs the company's letters: can be chosen as the signer of a letter and approves it.",
            ["documents.letters.work", "documents.outgoing.sign", CorePermissions.AttachmentsRead]),
        ("Documentation Head", "Heads the Documentation Office: registers, numbers and dispatches letters, confidential ones included, and keeps the list of departments.",
            ["documents.letters.work", "documents.incoming.*", "documents.outgoing.read", "documents.outgoing.edit", "documents.stamps.create", "documents.stamps.edit", "documents.confidential.read", CorePermissions.CompaniesRead, CorePermissions.DepartmentsRead, CorePermissions.DepartmentsCreate, CorePermissions.DepartmentsEdit, CorePermissions.HistoryRead,
             CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Documentation Officer", "Registers the letters that arrive, numbers those that leave, and dispatches both; opens a confidential letter only when they registered it or it was sent to them.",
            ["documents.letters.work", "documents.incoming.read", "documents.incoming.create", "documents.incoming.edit", "documents.incoming.cancel", "documents.outgoing.read", "documents.outgoing.edit", CorePermissions.CompaniesRead, CorePermissions.DepartmentsRead,
             CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("HR Officer", "Manages leave, attendance, per diem and expense claims, advances and separations.",
            ["hr.*", CorePermissions.CompaniesRead, CorePermissions.EmployeesRead, CorePermissions.HolidaysRead, CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
        ("Payroll Officer", "Prepares and submits payroll: salary structures, assignments and salary slips.",
            ["payroll.*", CorePermissions.CompaniesRead, CorePermissions.EmployeesRead, CorePermissions.HolidaysRead, CorePermissions.CostCentersRead,
             CorePermissions.HistoryRead, CorePermissions.AttachmentsRead, CorePermissions.AttachmentsCreate, CorePermissions.AttachmentsDelete]),
    ];

    public static async Task EnsureSystemRolesAsync(CoreDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var names = SystemRoles.Select(r => r.Name).ToList();
        var existing = await db.Roles.Where(r => names.Contains(r.Name)).ToDictionaryAsync(r => r.Name, cancellationToken).ConfigureAwait(false);
        foreach (var (name, description, permissions) in SystemRoles)
        {
            if (!existing.TryGetValue(name, out var role))
            {
                role = Role.Create(name, description, isSystem: true).Value;
                role.CreatedAt = clock.GetUtcNow();
                role.CreatedBy = "system";
                db.Roles.Add(role);
            }

            // New permissions added in later releases reach existing installations too; ones taken away are revoked.
            foreach (var permission in permissions)
            {
                role.Grant(permission);
            }

            foreach (var permission in RevokedFromSystemRoles.Where(r => r.Role == name).Select(r => r.Permission))
            {
                role.Revoke(permission);
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
