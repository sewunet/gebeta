using Gebeta.Modularity;
using Gebeta.Persistence;
using Gebeta.Restaurant.Application;
using Gebeta.Restaurant.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gebeta.Restaurant.Infrastructure.Persistence;

/// <summary>Restaurant's database: PostgreSQL schema <c>restaurant</c>, with its own migration history.</summary>
public sealed class RestaurantDbContext(DbContextOptions<RestaurantDbContext> options, TimeProvider? clock = null) : ModuleDbContext(options, clock), IRestaurantUnitOfWork
{
    public const string SchemaName = "restaurant";
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    public override string Schema => SchemaName;

    public DbSet<Outlet> Outlets => Set<Outlet>();
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<GuestOrder> Orders => Set<GuestOrder>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<Shift> Shifts => Set<Shift>();

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, SchemaName))
            .UseSnakeCaseNamingConvention();
}

internal sealed class OutletConfiguration : IEntityTypeConfiguration<Outlet>
{
    public void Configure(EntityTypeBuilder<Outlet> builder)
    {
        builder.ToTable("outlet");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.HasIndex(o => new { o.CompanyId, o.Code }).IsUnique();
        builder.Property(o => o.Code).HasMaxLength(20).IsRequired();
        builder.Property(o => o.Name).HasMaxLength(140).IsRequired();
        builder.Property(o => o.Address).HasMaxLength(300);
        builder.Property(o => o.Phone).HasMaxLength(30);
        builder.Property(o => o.ServiceChargePercent).HasPrecision(9, 6);
        builder.Property(o => o.FastingRule).HasConversion<string>().HasMaxLength(30);
        builder.Property(o => o.FiscalMachineNumber).HasMaxLength(40);
        builder.Property<List<ServiceType>>("_services").HasColumnName("services").IsJsonList();
        builder.Property<List<Room>>("_rooms").HasColumnName("rooms").IsJsonList();
        builder.Property<List<Station>>("_stations").HasColumnName("stations").IsJsonList();
        builder.Property<List<ServiceMenu>>("_serviceMenus").HasColumnName("service_menus").IsJsonList();
        builder.Property(o => o.Accounts).HasColumnType("jsonb").HasDefaultValueSql("'{}'").HasConversion(a => System.Text.Json.JsonSerializer.Serialize(a, (System.Text.Json.JsonSerializerOptions?)null),
            s => System.Text.Json.JsonSerializer.Deserialize<OutletAccounts>(s, (System.Text.Json.JsonSerializerOptions?)null) ?? new OutletAccounts());
        builder.Ignore(o => o.Services);
        builder.Ignore(o => o.Rooms);
        builder.Ignore(o => o.Stations);
        builder.Ignore(o => o.ServiceMenus);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // two requests saving the same outlet at the same moment cannot both win
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class MenuConfiguration : IEntityTypeConfiguration<Menu>
{
    public void Configure(EntityTypeBuilder<Menu> builder)
    {
        builder.ToTable("menu");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasIndex(m => new { m.CompanyId, m.Name }).IsUnique();
        builder.Property(m => m.Name).HasMaxLength(100).IsRequired();
        builder.Property<List<MenuSection>>("_sections").HasColumnName("sections").IsJsonList();
        builder.Property<List<MenuLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(m => m.Sections);
        builder.Ignore(m => m.Lines);
        builder.Property(m => m.CreatedBy).HasMaxLength(140);
        builder.Property(m => m.ModifiedBy).HasMaxLength(140);
        builder.Property<uint>("Version").IsRowVersion(); // a dish marked sold out at the moment prices are saved is not lost
        builder.Ignore(m => m.DomainEvents);
    }
}

internal sealed class GuestOrderConfiguration : IEntityTypeConfiguration<GuestOrder>
{
    public void Configure(EntityTypeBuilder<GuestOrder> builder)
    {
        builder.ToTable("guest_order");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.HasIndex(o => new { o.CompanyId, o.Number }).IsUnique();
        builder.HasIndex(o => new { o.OutletId, o.BusinessDay });
        builder.HasIndex(o => o.OutletId, "Open").HasFilter("status = 'Open'").HasDatabaseName("ix_guest_order_open");
        builder.Property(o => o.Number).HasMaxLength(60).IsRequired();
        builder.Property(o => o.Service).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.WaiterName).HasMaxLength(450);
        builder.Property(o => o.GuestName).HasMaxLength(140);
        builder.Property(o => o.Phone).HasMaxLength(30);
        builder.Property(o => o.Address).HasMaxLength(300);
        builder.Property(o => o.Note).HasMaxLength(300);
        builder.Property(o => o.CancelReason).HasMaxLength(200);
        builder.ComplexProperty(o => o.Charges, c =>
        {
            c.Property(x => x.ServiceChargePercent).HasPrecision(9, 6);
            c.Property(x => x.TaxPercent).HasPrecision(9, 6);
            c.Property(x => x.TaxName).HasMaxLength(10);
        });
        builder.Property<List<Guid>>("_tableIds").HasColumnName("table_ids").IsRequired();
        builder.Property<List<OrderRound>>("_rounds").HasColumnName("rounds").IsJsonList();
        builder.Property<List<OrderLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Property<List<KitchenTicket>>("_tickets").HasColumnName("tickets").IsJsonList().HasDefaultValueSql("'[]'::jsonb");
        builder.HasIndex(o => o.OutletId, "Kitchen").HasFilter("has_open_tickets").HasDatabaseName("ix_guest_order_kitchen");
        builder.Ignore(o => o.Tickets);
        builder.Ignore(o => o.TableIds);
        builder.Ignore(o => o.Rounds);
        builder.Ignore(o => o.Lines);
        builder.Property(o => o.CreatedBy).HasMaxLength(140);
        builder.Property(o => o.ModifiedBy).HasMaxLength(140);
        builder.Ignore(o => o.DomainEvents);
    }
}

internal sealed class BillConfiguration : IEntityTypeConfiguration<Bill>
{
    public void Configure(EntityTypeBuilder<Bill> builder)
    {
        builder.ToTable("bill");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasIndex(b => new { b.CompanyId, b.Number }).IsUnique();
        builder.HasIndex(b => new { b.OutletId, b.BusinessDay });
        builder.HasIndex(b => b.OrderId);
        builder.HasIndex(b => b.ShiftId);
        builder.Property(b => b.Number).HasMaxLength(60).IsRequired();
        builder.Property(b => b.DiscountReason).HasMaxLength(200);
        builder.Property(b => b.TaxName).HasMaxLength(10).IsRequired();
        builder.Property(b => b.TaxPercent).HasPrecision(9, 6);
        foreach (var amount in new[] { nameof(Bill.Discount), nameof(Bill.Net), nameof(Bill.Packaging), nameof(Bill.ServiceCharge), nameof(Bill.Tax), nameof(Bill.Total) })
        {
            builder.Property<decimal>(amount).HasPrecision(18, 2);
        }

        builder.Property(b => b.BuyerName).HasMaxLength(140);
        builder.Property(b => b.BuyerTin).HasMaxLength(10);
        builder.Property(b => b.FiscalReceiptNumber).HasMaxLength(40);
        builder.Property<List<BillLine>>("_lines").HasColumnName("lines").IsJsonList();
        builder.Ignore(b => b.Lines);
        builder.Ignore(b => b.Payments);
        builder.Ignore(b => b.Refunded);
        builder.Ignore(b => b.HasOwnInvoice);
        builder.OwnsMany<BillPayment>("_payments", p =>
        {
            p.ToTable("bill_payment");
            p.WithOwner().HasForeignKey("BillId");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.HasIndex(x => x.ShiftId);
            // One transaction pays one bill: the guest cannot show the same Telebirr message twice, at any outlet.
            p.HasIndex(x => new { x.CompanyId, x.Method, x.TransactionNumber }).IsUnique().HasFilter("amount > 0 AND transaction_number IS NOT NULL")
                .HasDatabaseName("ix_bill_payment_transaction");
            p.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
            p.Property(x => x.Amount).HasPrecision(18, 2);
            p.Property(x => x.Tendered).HasPrecision(18, 2);
            p.Property(x => x.TransactionNumber).HasMaxLength(60);
            p.Property(x => x.Reason).HasMaxLength(200);
            p.Property(x => x.By).HasMaxLength(140).IsRequired();
        });
        builder.Property(b => b.CreatedBy).HasMaxLength(140);
        builder.Property(b => b.ModifiedBy).HasMaxLength(140);
        builder.Ignore(b => b.DomainEvents);
    }
}

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("shift");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasIndex(s => new { s.CompanyId, s.Number }).IsUnique();
        builder.HasIndex(s => new { s.OutletId, s.OpenedAt });
        builder.HasIndex(s => new { s.OutletId, s.Cashier }).IsUnique().HasFilter("closed_at IS NULL"); // one open shift per cashier
        builder.Property(s => s.Number).HasMaxLength(60).IsRequired();
        builder.Property(s => s.Cashier).HasMaxLength(140).IsRequired();
        builder.Property(s => s.OpeningFloat).HasPrecision(18, 2);
        builder.Property(s => s.CountedCash).HasPrecision(18, 2);
        builder.Property(s => s.ExpectedCash).HasPrecision(18, 2);
        builder.Ignore(s => s.Difference);
        builder.Property(s => s.Remark).HasMaxLength(300);
        builder.Ignore(s => s.IsOpen);
        builder.Property(s => s.CreatedBy).HasMaxLength(140);
        builder.Property(s => s.ModifiedBy).HasMaxLength(140);
        builder.Ignore(s => s.DomainEvents);
    }
}

internal sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("recipe");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.CompanyId, r.ItemId }).IsUnique();
        builder.Property(r => r.Yield).HasPrecision(18, 3);
        builder.Property<List<Ingredient>>("_ingredients").HasColumnName("ingredients").IsJsonList();
        builder.Ignore(r => r.Ingredients);
        builder.Property(r => r.CreatedBy).HasMaxLength(140);
        builder.Property(r => r.ModifiedBy).HasMaxLength(140);
        builder.Ignore(r => r.DomainEvents);
    }
}

internal sealed class RestaurantNumbers(RestaurantDbContext db, DocumentNumbering numbering) : ModuleDocumentNumbers(db, numbering), IRestaurantNumbers;

internal sealed class RestaurantRepository(RestaurantDbContext db) : IRestaurantRepository
{
    public Task<Outlet?> GetOutletAsync(Guid id, CancellationToken cancellationToken) => db.Outlets.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Outlet>> ListOutletsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Outlets.AsNoTracking().Where(o => o.CompanyId == companyId).OrderBy(o => o.Code).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Outlet outlet) => db.Outlets.Add(outlet);

    public Task<Menu?> GetMenuAsync(Guid id, CancellationToken cancellationToken) => db.Menus.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Menu>> ListMenusAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Menus.AsNoTracking().Where(m => m.CompanyId == companyId).OrderBy(m => m.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Menu menu) => db.Menus.Add(menu);

    public async Task<IReadOnlyList<Recipe>> ListRecipesAsync(Guid companyId, CancellationToken cancellationToken) =>
        await db.Recipes.Where(r => r.CompanyId == companyId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Recipe recipe) => db.Recipes.Add(recipe);

    public void Remove(Recipe recipe) => db.Recipes.Remove(recipe);

    public Task<decimal> NetSalesAsync(Guid outletId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        db.Bills.Where(b => b.OutletId == outletId && b.BusinessDay >= from && b.BusinessDay <= to && b.Total > 0m)
            .SumAsync(b => b.Net * (b.Total + EF.Property<List<BillPayment>>(b, "_payments").Where(p => p.Amount < 0m).Sum(p => p.Amount)) / b.Total, cancellationToken);

    public IAsyncEnumerable<SoldBill> ReadBillsAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        db.Bills.AsNoTracking().Where(b => outletIds.Contains(b.OutletId) && b.BusinessDay >= from && b.BusinessDay <= to)
            .Join(db.Orders, b => b.OrderId, o => o.Id, (b, o) => new SoldBill(b, o.Service, o.WaiterName ?? o.CreatedBy ?? "", o.Guests, o.CreatedAt, o.GuestName, o.Phone)).AsAsyncEnumerable();

    public IAsyncEnumerable<GuestOrder> ReadOrdersAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().Where(o => outletIds.Contains(o.OutletId) && o.BusinessDay >= from && o.BusinessDay <= to).AsAsyncEnumerable();

    public async Task<IReadOnlyList<Shift>> ListClosedShiftsAsync(IReadOnlyList<Guid> outletIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Shifts.AsNoTracking().Where(s => outletIds.Contains(s.OutletId) && s.ClosedAt != null && s.BusinessDay >= from && s.BusinessDay <= to).ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task LockOutletAsync(Guid outletId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM restaurant.outlet WHERE id = {outletId} FOR NO KEY UPDATE", cancellationToken);

    public Task<Guid?> OutletOfOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Orders.Where(o => o.Id == orderId).Select(o => (Guid?)o.OutletId).FirstOrDefaultAsync(cancellationToken);

    public Task<GuestOrder?> GetOrderAsync(Guid id, CancellationToken cancellationToken) => db.Orders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<GuestOrder>> ListOpenOrdersAsync(Guid outletId, CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking().Where(o => o.OutletId == outletId && o.Status == OrderStatus.Open).OrderBy(o => o.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<GuestOrder>> ListOrdersAsync(Guid outletId, DateOnly businessDay, CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking().Where(o => o.OutletId == outletId && o.BusinessDay == businessDay).OrderByDescending(o => o.CreatedAt).ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<GuestOrder>> ListKitchenOrdersAsync(Guid outletId, CancellationToken cancellationToken) =>
        await db.Orders.AsNoTracking().Where(o => o.OutletId == outletId && o.HasOpenTickets).OrderBy(o => o.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(GuestOrder order) => db.Orders.Add(order);

    public Task<Guid?> OutletOfBillAsync(Guid billId, CancellationToken cancellationToken) =>
        db.Bills.Where(b => b.Id == billId).Select(b => (Guid?)b.OutletId).FirstOrDefaultAsync(cancellationToken);

    public Task<Bill?> GetBillAsync(Guid id, CancellationToken cancellationToken) => db.Bills.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Bill>> ListBillsAsync(Guid outletId, DateOnly businessDay, CancellationToken cancellationToken) =>
        await db.Bills.AsNoTracking().Where(b => b.OutletId == outletId && b.BusinessDay == businessDay).OrderByDescending(b => b.CreatedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Bill>> ListBillsOfShiftAsync(Guid shiftId, CancellationToken cancellationToken) =>
        await db.Bills.AsNoTracking().Where(b => b.ShiftId == shiftId || EF.Property<List<BillPayment>>(b, "_payments").Any(p => p.ShiftId == shiftId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(Guid ShiftId, PaymentMethod Method, decimal Amount)>> MoneyOfShiftsAsync(IReadOnlyCollection<Guid> shiftIds, CancellationToken cancellationToken)
    {
        var ids = shiftIds.ToList();
        var sums = await db.Bills.AsNoTracking().SelectMany(b => EF.Property<List<BillPayment>>(b, "_payments")).Where(p => ids.Contains(p.ShiftId))
            .GroupBy(p => new { p.ShiftId, p.Method }).Select(g => new { g.Key.ShiftId, g.Key.Method, Amount = g.Sum(p => p.Amount) }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return sums.Select(s => (s.ShiftId, s.Method, s.Amount)).ToList();
    }

    public async Task<string?> BillOfTransactionAsync(Guid companyId, PaymentMethod method, string transactionNumber, CancellationToken cancellationToken)
    {
        // Until the caller commits, nobody at another outlet gets past this point with the same number.
        var key = $"restaurant.bill_payment/{companyId}/{method}/{transactionNumber}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken).ConfigureAwait(false);
        return await db.Bills.AsNoTracking().Where(b => b.CompanyId == companyId
                && EF.Property<List<BillPayment>>(b, "_payments").Any(p => p.Method == method && p.TransactionNumber == transactionNumber && p.Amount > 0m))
            .Select(b => b.Number).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Add(Bill bill) => db.Bills.Add(bill);

    public Task<Guid?> OutletOfShiftAsync(Guid shiftId, CancellationToken cancellationToken) =>
        db.Shifts.Where(s => s.Id == shiftId).Select(s => (Guid?)s.OutletId).FirstOrDefaultAsync(cancellationToken);

    public Task<Shift?> GetShiftAsync(Guid id, CancellationToken cancellationToken) => db.Shifts.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Shift>> ListOpenShiftsAsync(Guid outletId, CancellationToken cancellationToken) =>
        await db.Shifts.AsNoTracking().Where(s => s.OutletId == outletId && s.ClosedAt == null).OrderBy(s => s.OpenedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Shift>> ListShiftsAsync(Guid outletId, int count, CancellationToken cancellationToken) =>
        await db.Shifts.AsNoTracking().Where(s => s.OutletId == outletId).OrderByDescending(s => s.OpenedAt).Take(count).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Shift shift) => db.Shifts.Add(shift);
}

internal sealed class RestaurantMigrator(RestaurantDbContext db) : IModuleMigrator
{
    public string ModuleId => RestaurantModule.Id;

    public Task MigrateAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}

internal sealed class RestaurantDbContextDesignTimeFactory : IDesignTimeDbContextFactory<RestaurantDbContext>
{
    public RestaurantDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<RestaurantDbContext>();
        RestaurantDbContext.Configure(options, "Host=localhost;Port=5434;Database=gebeta;Username=gebeta");
        return new RestaurantDbContext(options.Options);
    }
}

/// <summary>
/// Meals on credit in shifts still open, for the credit limit. When the shift closes they go to Accounting as invoices, which counts them from then on.
/// </summary>
internal sealed class CreditMealsExposure(RestaurantDbContext db) : Gebeta.Application.ICustomerExposureSource
{
    public async Task<Gebeta.Application.CreditExposure> ExposureAsync(Guid companyId, Guid customerId, CancellationToken cancellationToken)
    {
        var owed = await db.Bills.AsNoTracking().Where(b => b.CompanyId == companyId && b.CustomerId == customerId)
            .SelectMany(b => EF.Property<List<BillPayment>>(b, "_payments")).Where(p => p.Method == PaymentMethod.Credit && db.Shifts.Any(s => s.Id == p.ShiftId && s.ClosedAt == null))
            .SumAsync(p => p.Amount, cancellationToken).ConfigureAwait(false);
        return new Gebeta.Application.CreditExposure(RestaurantModule.Id, "Restaurant bills on credit", owed, new Dictionary<string, decimal>());
    }
}
