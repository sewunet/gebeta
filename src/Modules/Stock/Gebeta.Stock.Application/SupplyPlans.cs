using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Requests;

namespace Gebeta.Stock.Application;

public sealed record SupplyPlanLineInput(Guid ItemId, decimal Qty, decimal EstimatedRate);

/// <param name="InYear">Any date in the fiscal year the plan covers (the next year's plan is prepared before it starts).</param>
public sealed record CreateSupplyPlanCommand(Guid CompanyId, DateOnly Date, DateOnly InYear, string Department, IReadOnlyList<SupplyPlanLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null)
    : ICommand<SupplyPlanDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateSupplyPlanCommand(Guid Id, CreateSupplyPlanCommand Body) : ICommand<SupplyPlanDto>;

public sealed record DeleteSupplyPlanCommand(Guid Id) : ICommand<SupplyPlanDto>;

public enum SupplyPlanAction
{
    Submit,
    Cancel,
}

public sealed record SupplyPlanActionCommand(Guid Id, SupplyPlanAction Action) : ICommand<SupplyPlanDto>;

public sealed record GetSupplyPlanQuery(Guid Id) : IQuery<SupplyPlanDto>;

public sealed record ListSupplyPlansQuery(Guid CompanyId) : IQuery<IReadOnlyList<SupplyPlanDto>>;

/// <summary>Annual supply plans per department, measured against the department's approved material requests (docs/modules/stock.md, "Supply plans").</summary>
public sealed class SupplyPlanHandler(
    ISupplyPlanRepository plans,
    IMaterialRequestRepository requests,
    IItemDirectory items,
    ICompanyDirectory companies,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IStockNumbers numbers,
    IStockUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateSupplyPlanCommand, SupplyPlanDto>,
      ICommandHandler<UpdateSupplyPlanCommand, SupplyPlanDto>,
      ICommandHandler<DeleteSupplyPlanCommand, SupplyPlanDto>,
      ICommandHandler<SupplyPlanActionCommand, SupplyPlanDto>,
      IQueryHandler<GetSupplyPlanQuery, SupplyPlanDto>,
      IQueryHandler<ListSupplyPlansQuery, IReadOnlyList<SupplyPlanDto>>
{
    public const string Pattern = "SPL-.FY.-.#####";

    public async Task<Result<SupplyPlanDto>> Handle(CreateSupplyPlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var plan = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, plan, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await plans.LiveAsync(plan.CompanyId, plan.DepartmentKey, plan.YearStart, cancellationToken).ConfigureAwait(false) is { } live)
        {
            return Error.Validation($"{plan.Department} already has a plan for {plan.FiscalYear} ({live.Name}); cancel it and amend it to make a revised one.");
        }

        // Numbered in the year it covers, though prepared before it starts.
        plan.AssignName(await numbers.NextAsync(command.CompanyId, plan.DocumentType, Pattern, plan.YearStart, cancellationToken).ConfigureAwait(false));
        plan.CreatedAt = clock.GetUtcNow();
        plan.CreatedBy = currentUser.Username;
        plans.Add(plan);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SupplyPlanDto>> Handle(UpdateSupplyPlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Supply plan", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        // One live plan a department a year: the draft itself does not count.
        var plan = built.Value;
        if (await plans.LiveAsync(plan.CompanyId, plan.DepartmentKey, plan.YearStart, cancellationToken).ConfigureAwait(false) is { } live && live.Id != draft.Id)
        {
            return Error.Validation($"{plan.Department} already has a plan for {plan.FiscalYear} ({live.Name}); cancel it and amend it to make a revised one.");
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SupplyPlanDto>> Handle(DeleteSupplyPlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Supply plan", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The plan the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<SupplyPlan>> BuildAsync(CreateSupplyPlanCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)
            || await companies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is not { } company)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<SupplyPlanLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            lines.Add(new SupplyPlanLine(item.Id, item.Code, item.Name, item.Uom, l.Qty, l.EstimatedRate));
        }

        SupplyPlan plan;
        try
        {
            plan = SupplyPlan.Create(command.CompanyId, command.Date, command.Department, YearOf(command.InYear, company.UsesEthiopianFiscalYear), lines, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return plan;
    }

    public async Task<Result<SupplyPlanDto>> Handle(SupplyPlanActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return Error.NotFound("Supply plan", command.Id);
        }

        try
        {
            if (command.Action == SupplyPlanAction.Submit)
            {
                plan.Submit();
            }
            else
            {
                plan.Cancel();
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        plan.ModifiedAt = clock.GetUtcNow();
        plan.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SupplyPlanDto>> Handle(GetSupplyPlanQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var plan = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return plan is null ? Error.NotFound("Supply plan", query.Id) : await ToDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SupplyPlanDto>>> Handle(ListSupplyPlansQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await plans.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        if (list.Count == 0)
        {
            return Result.Success<IReadOnlyList<SupplyPlanDto>>([]);
        }

        var approved = await ApprovedRequestsAsync(query.CompanyId, list.Min(p => p.YearStart), list.Max(p => p.YearEnd), cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<SupplyPlanDto>>(list.Select(p => ToDto(p, approved, links.GetValueOrDefault(p.Id))).ToList());
    }

    /// <summary>A fiscal year: Hamle 1 – Sene 30 (Ethiopian, named after the year it ends in) or January – December.</summary>
    public static (string Label, DateOnly Start, DateOnly End) YearOf(DateOnly date, bool ethiopian)
    {
        if (ethiopian)
        {
            var fy = EthiopianFiscalYear.Containing(date);
            return (fy.ToString(), fy.StartDate, fy.EndDate);
        }

        return ($"FY {date.Year}", new DateOnly(date.Year, 1, 1), new DateOnly(date.Year, 12, 31));
    }

    private async Task<SupplyPlan?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await plans.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return plan is not null && await access.CanAccessAsync(plan.CompanyId, cancellationToken).ConfigureAwait(false) ? plan : null;
    }

    private async Task<List<MaterialRequest>> ApprovedRequestsAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        (await requests.ListAsync(companyId, from, to, cancellationToken).ConfigureAwait(false))
        .Where(r => r.DocStatus == DocStatus.Submitted && r.Approval == ApprovalStatus.Approved).ToList();

    private async Task<SupplyPlanDto> ToDtoAsync(SupplyPlan plan, CancellationToken cancellationToken) =>
        ToDto(plan, await ApprovedRequestsAsync(plan.CompanyId, plan.YearStart, plan.YearEnd, cancellationToken).ConfigureAwait(false),
            await DocumentLifecycle.LinksAsync(unitOfWork, plan, cancellationToken).ConfigureAwait(false));

    private static SupplyPlanDto ToDto(SupplyPlan plan, IReadOnlyList<MaterialRequest> approved, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default)
    {
        var mine = approved.Where(r => plan.Covers(r.Department, r.PostingDate)).ToList();
        var requested = mine.SelectMany(r => r.Lines.Select(l => (Request: r.Name ?? string.Empty, Line: l))).GroupBy(x => x.Line.ItemId).ToDictionary(g => g.Key);
        var lines = plan.Lines.Select(l =>
        {
            var asked = requested.TryGetValue(l.ItemId, out var g) ? g.Sum(x => x.Line.Qty) : 0m;
            return new SupplyPlanLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, l.EstimatedRate, Rounding.ToCurrency(l.Qty * l.EstimatedRate), asked,
                Math.Max(l.Qty - asked, 0m), asked > l.Qty);
        }).ToList();
        var planned = plan.Lines.Select(l => l.ItemId).ToHashSet();
        var unplanned = requested.Where(kv => !planned.Contains(kv.Key)).Select(kv =>
        {
            var first = kv.Value.First().Line;
            return new UnplannedRequestDto(first.ItemId, first.ItemCode, first.ItemName, first.Uom, kv.Value.Sum(x => x.Line.Qty),
                kv.Value.Select(x => x.Request).Distinct().Order(StringComparer.Ordinal).ToList());
        }).OrderBy(u => u.ItemCode, StringComparer.OrdinalIgnoreCase).ToList();
        return new SupplyPlanDto(plan.Id, plan.Name, plan.CompanyId, plan.PostingDate, plan.Department, plan.FiscalYear, plan.YearStart, plan.YearEnd,
            plan.DocStatus.ToString(), plan.Remark, lines, plan.EstimatedTotal, unplanned, plan.CreatedBy, plan.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id,
            links.AmendedBy?.Number);
    }
}
