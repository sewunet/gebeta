using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gebeta.Core.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RightsPerAction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // One right used to cover several actions ("manage"; "submit" was cancelling too). Every role, a company's own included, now holds the
            // rights that replace it, so nobody can do more or less than before. Wildcards (accounting.*) cover the new names as they are.
            migrationBuilder.Sql("""
                WITH split(old, new) AS (
                    VALUES
                        ('accounting.budgets.manage', ARRAY['accounting.budgets.create', 'accounting.budgets.edit', 'accounting.budgets.delete']),
                        ('accounting.recurring.manage', ARRAY['accounting.recurring.create', 'accounting.recurring.edit', 'accounting.recurring.delete']),
                        ('accounting.accounts.manage', ARRAY['accounting.accounts.create']),
                        ('accounting.banking.manage', ARRAY['accounting.banking.create', 'accounting.banking.edit']),
                        ('accounting.invoices.create', ARRAY['accounting.invoices.create', 'accounting.invoices.edit']),
                        ('accounting.invoices.submit', ARRAY['accounting.invoices.submit', 'accounting.invoices.cancel']),
                        ('accounting.payments.create', ARRAY['accounting.payments.create', 'accounting.payments.cancel']),
                        ('assets.assets.manage', ARRAY['assets.assets.create', 'assets.assets.edit', 'assets.assets.submit', 'assets.assets.cancel']),
                        ('assets.depreciation.post', ARRAY['assets.depreciation.post', 'assets.depreciation.cancel']),
                        ('buying.tenders.manage', ARRAY['buying.tenders.create', 'buying.tenders.edit', 'buying.tenders.cancel']),
                        ('buying.transport.manage', ARRAY['buying.transport.create', 'buying.transport.edit', 'buying.transport.cancel']),
                        ('buying.lc.manage', ARRAY['buying.lc.create', 'buying.lc.edit', 'buying.lc.cancel']),
                        ('buying.rfq.manage', ARRAY['buying.rfq.create', 'buying.rfq.edit', 'buying.rfq.cancel']),
                        ('buying.orders.submit', ARRAY['buying.orders.submit', 'buying.orders.cancel']),
                        ('buying.agreements.submit', ARRAY['buying.agreements.submit', 'buying.agreements.cancel']),
                        ('cash.settings.manage', ARRAY['cash.settings.edit']),
                        ('cash.cashiers.manage', ARRAY['cash.cashiers.create']),
                        ('core.parties.manage', ARRAY['core.parties.create', 'core.parties.edit']),
                        ('core.items.manage', ARRAY['core.items.create', 'core.items.edit']),
                        ('core.departments.manage', ARRAY['core.departments.create', 'core.departments.edit']),
                        ('core.cost-centers.manage', ARRAY['core.cost-centers.create', 'core.cost-centers.edit']),
                        ('core.employees.manage', ARRAY['core.employees.create', 'core.employees.edit']),
                        ('core.companies.manage', ARRAY['core.companies.edit']),
                        ('core.users.manage', ARRAY['core.users.create', 'core.users.edit']),
                        ('core.roles.manage', ARRAY['core.roles.create', 'core.roles.edit', 'core.roles.delete']),
                        ('core.naming-series.manage', ARRAY['core.naming-series.edit']),
                        ('core.holidays.manage', ARRAY['core.holidays.create']),
                        ('core.alerts.manage', ARRAY['core.alerts.create', 'core.alerts.edit', 'core.alerts.delete']),
                        ('core.attachments.manage', ARRAY['core.attachments.create', 'core.attachments.delete']),
                        ('documents.incoming.manage', ARRAY['documents.incoming.create', 'documents.incoming.edit', 'documents.incoming.cancel']),
                        ('documents.outgoing.manage', ARRAY['documents.outgoing.edit']),
                        ('documents.stamps.manage', ARRAY['documents.stamps.create', 'documents.stamps.edit']),
                        ('hr.grades.manage', ARRAY['hr.grades.create', 'hr.grades.edit']),
                        ('hr.separations.manage', ARRAY['hr.separations.create', 'hr.separations.edit', 'hr.separations.submit', 'hr.separations.cancel']),
                        ('hr.discipline.manage', ARRAY['hr.discipline.create', 'hr.discipline.edit', 'hr.discipline.cancel']),
                        ('hr.guarantees.manage', ARRAY['hr.guarantees.create', 'hr.guarantees.edit', 'hr.guarantees.submit', 'hr.guarantees.cancel']),
                        ('hr.jobs.manage', ARRAY['hr.jobs.create', 'hr.jobs.edit', 'hr.jobs.cancel']),
                        ('hr.vacancies.manage', ARRAY['hr.vacancies.create', 'hr.vacancies.edit', 'hr.vacancies.cancel']),
                        ('hr.appraisals.manage', ARRAY['hr.appraisals.create', 'hr.appraisals.edit', 'hr.appraisals.cancel']),
                        ('hr.leave-plans.manage', ARRAY['hr.leave-plans.create', 'hr.leave-plans.edit', 'hr.leave-plans.approve', 'hr.leave-plans.cancel']),
                        ('hr.training.manage', ARRAY['hr.training.create', 'hr.training.edit', 'hr.training.approve', 'hr.training.cancel']),
                        ('hr.records.manage', ARRAY['hr.records.edit']),
                        ('hr.attendance.manage', ARRAY['hr.attendance.create', 'hr.attendance.edit', 'hr.attendance.delete']),
                        ('hr.claims.approve', ARRAY['hr.claims.approve', 'hr.claims.cancel']),
                        ('hr.leave.approve', ARRAY['hr.leave.approve', 'hr.leave.cancel']),
                        ('manufacturing.workstations.manage', ARRAY['manufacturing.workstations.create', 'manufacturing.workstations.edit']),
                        ('manufacturing.boms.manage', ARRAY['manufacturing.boms.create', 'manufacturing.boms.edit', 'manufacturing.boms.delete']),
                        ('manufacturing.maintenance.manage', ARRAY['manufacturing.maintenance.create', 'manufacturing.maintenance.edit', 'manufacturing.maintenance.cancel']),
                        ('manufacturing.work-orders.manage', ARRAY['manufacturing.work-orders.create', 'manufacturing.work-orders.edit']),
                        ('manufacturing.work-orders.submit', ARRAY['manufacturing.work-orders.submit', 'manufacturing.work-orders.cancel']),
                        ('payroll.additional-salary.manage', ARRAY['payroll.additional-salary.create', 'payroll.additional-salary.submit', 'payroll.additional-salary.cancel']),
                        ('payroll.scale.manage', ARRAY['payroll.scale.create', 'payroll.scale.edit']),
                        ('payroll.distributions.manage', ARRAY['payroll.distributions.create', 'payroll.distributions.cancel']),
                        ('payroll.loans.manage', ARRAY['payroll.loans.create', 'payroll.loans.edit', 'payroll.loans.submit', 'payroll.loans.cancel']),
                        ('payroll.structures.manage', ARRAY['payroll.structures.create']),
                        ('payroll.assignments.manage', ARRAY['payroll.assignments.create']),
                        ('payroll.piecework.manage', ARRAY['payroll.piecework.create', 'payroll.piecework.edit']),
                        ('payroll.piecework.submit', ARRAY['payroll.piecework.submit', 'payroll.piecework.cancel']),
                        ('payroll.overtime.manage', ARRAY['payroll.overtime.create', 'payroll.overtime.edit']),
                        ('payroll.overtime.submit', ARRAY['payroll.overtime.submit', 'payroll.overtime.cancel']),
                        ('payroll.profiles.manage', ARRAY['payroll.profiles.edit']),
                        ('payroll.runs.manage', ARRAY['payroll.runs.create', 'payroll.runs.edit', 'payroll.runs.submit']),
                        ('restaurant.setup.manage', ARRAY['restaurant.setup.create', 'restaurant.setup.edit']),
                        ('restaurant.recipes.manage', ARRAY['restaurant.recipes.edit', 'restaurant.recipes.delete']),
                        ('restaurant.menus.manage', ARRAY['restaurant.menus.create', 'restaurant.menus.edit']),
                        ('selling.quotations.manage', ARRAY['selling.quotations.create', 'selling.quotations.edit', 'selling.quotations.cancel']),
                        ('selling.margins.manage', ARRAY['selling.margins.edit']),
                        ('selling.guarantees.manage', ARRAY['selling.guarantees.create', 'selling.guarantees.edit']),
                        ('selling.prices.manage', ARRAY['selling.prices.create', 'selling.prices.edit']),
                        ('selling.orders.submit', ARRAY['selling.orders.submit', 'selling.orders.cancel']),
                        ('stock.warehouses.manage', ARRAY['stock.warehouses.create', 'stock.warehouses.edit']),
                        ('stock.entries.submit', ARRAY['stock.entries.submit', 'stock.entries.cancel']),
                        ('stock.landedcosts.submit', ARRAY['stock.landedcosts.submit', 'stock.landedcosts.cancel']),
                        ('stock.requests.create', ARRAY['stock.requests.create', 'stock.requests.cancel'])
                )
                UPDATE core.role r
                SET permissions = (
                    SELECT COALESCE(array_agg(p.permission ORDER BY p.first), '{}')
                    FROM (
                        SELECT n.permission, min(h.position * 100 + n.position) AS first
                        FROM unnest(r.permissions) WITH ORDINALITY AS h(permission, position)
                        LEFT JOIN split s ON s.old = h.permission
                        CROSS JOIN LATERAL unnest(COALESCE(s.new, ARRAY[h.permission])) WITH ORDINALITY AS n(permission, position)
                        GROUP BY n.permission
                    ) p)
                WHERE r.permissions && (SELECT array_agg(old) FROM split);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing: which of the new rights came from an old one is not known, and the old names would be lost on roles changed since.
        }
    }
}
