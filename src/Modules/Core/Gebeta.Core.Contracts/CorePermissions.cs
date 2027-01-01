namespace Gebeta.Core.Contracts;

/// <summary>Permissions defined by the Core module.</summary>
public static class CorePermissions
{
    public const string CompaniesRead = "core.companies.read";
    public const string CompaniesCreate = "core.companies.create";
    public const string CompaniesEdit = "core.companies.edit";

    /// <summary>See and use every company, not only the ones assigned to the user.</summary>
    public const string CompaniesAccessAll = "core.companies.access-all";
    public const string UsersRead = "core.users.read";
    public const string UsersCreate = "core.users.create";
    public const string UsersEdit = "core.users.edit";
    public const string RolesRead = "core.roles.read";
    public const string RolesCreate = "core.roles.create";
    public const string RolesEdit = "core.roles.edit";
    public const string RolesDelete = "core.roles.delete";
    public const string NamingSeriesRead = "core.naming-series.read";
    public const string NamingSeriesEdit = "core.naming-series.edit";
    public const string HolidaysRead = "core.holidays.read";
    public const string HolidaysCreate = "core.holidays.create";
    public const string EmployeesRead = "core.employees.read";
    public const string EmployeesCreate = "core.employees.create";
    public const string EmployeesEdit = "core.employees.edit";
    public const string PartiesRead = "core.parties.read";
    public const string PartiesCreate = "core.parties.create";
    public const string PartiesEdit = "core.parties.edit";
    public const string ItemsRead = "core.items.read";
    public const string ItemsCreate = "core.items.create";
    public const string ItemsEdit = "core.items.edit";
    public const string CostCentersRead = "core.cost-centers.read";
    public const string CostCentersCreate = "core.cost-centers.create";
    public const string CostCentersEdit = "core.cost-centers.edit";

    /// <summary>See departments and who leads them; keep them.</summary>
    public const string DepartmentsRead = "core.departments.read";
    public const string DepartmentsCreate = "core.departments.create";
    public const string DepartmentsEdit = "core.departments.edit";

    /// <summary>The change history of any record (who changed what, when); checked by the platform endpoint /api/history.</summary>
    public const string HistoryRead = "core.history.read";

    /// <summary>See and download the files attached to records; add and remove them.</summary>
    public const string AttachmentsRead = "core.attachments.read";
    public const string AttachmentsCreate = "core.attachments.create";
    public const string AttachmentsDelete = "core.attachments.delete";

    /// <summary>See alert rules and the conditions modules offer; create, change, switch and run them.</summary>
    public const string AlertsRead = "core.alerts.read";
    public const string AlertsCreate = "core.alerts.create";
    public const string AlertsEdit = "core.alerts.edit";
    public const string AlertsDelete = "core.alerts.delete";

    /// <summary>
    /// Keep the company's print designs: create, change and delete them. Printing with a design needs no right of its own: whoever may open a
    /// document may print it.
    /// </summary>
    public const string PrintDesignsCreate = "core.print-designs.create";
    public const string PrintDesignsEdit = "core.print-designs.edit";
    public const string PrintDesignsDelete = "core.print-designs.delete";

    /// <summary>
    /// A credit controller: set or change a customer's credit limit, and submit a sales order or sales invoice that takes a customer over it.
    /// <see cref="PartiesManage"/> alone cannot change a limit, so whoever sells cannot raise their own customer's.
    /// </summary>
    public const string CreditControl = "core.parties.credit-control";
}
