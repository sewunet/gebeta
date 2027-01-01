using Gebeta.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.Piecework;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Application;

public sealed record CreatePieceRateCommand(Guid CompanyId, string Operation, string Uom, decimal Rate) : ICommand<PieceRateDto>;

public sealed record UpdatePieceRateCommand(Guid Id, string Operation, string Uom, decimal Rate, bool IsActive) : ICommand<PieceRateDto>;

public sealed record ListPieceRatesQuery(Guid CompanyId) : IQuery<IReadOnlyList<PieceRateDto>>;

public sealed record PieceworkLineInput(Guid EmployeeId, DateOnly Date, string Operation, decimal Quantity, string? Source);

public sealed record CreatePieceworkSheetCommand(Guid CompanyId, DateOnly PayrollDate, IReadOnlyList<PieceworkLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null) : ICommand<PieceworkSheetDto>;

/// <summary>Deletes a draft sheet, never submitted, so nothing was paid.</summary>
public sealed record DeletePieceworkSheetCommand(Guid Id) : ICommand<PieceworkSheetDto>;

public sealed record UpdatePieceworkSheetCommand(Guid Id, DateOnly PayrollDate, IReadOnlyList<PieceworkLineInput> Lines, string? Remark) : ICommand<PieceworkSheetDto>;

public sealed record SubmitPieceworkSheetCommand(Guid Id) : ICommand<PieceworkSheetDto>;

public sealed record CancelPieceworkSheetCommand(Guid Id) : ICommand<PieceworkSheetDto>;

public sealed record GetPieceworkSheetQuery(Guid Id) : IQuery<PieceworkSheetDto>;

public sealed record ListPieceworkSheetsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<PieceworkSheetDto>>;

/// <summary>Piece work from the units employees completed on job cards between two dates (not saved).</summary>
public sealed record SuggestPieceworkQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<PieceworkSuggestionDto>;

/// <summary>
/// Piece-rate pay: rates per operation, and sheets of units per employee, day and operation, paid as a taxable additional salary with the month's slip.
/// Units can be suggested from job cards; the same employee, day and operation is never on two sheets that are not cancelled, so nothing is paid twice.
/// </summary>
public sealed class PieceworkHandler(
    IPieceworkRepository sheets,
    IEmployeeDirectory employees,
    IShopFloorTime shopFloor,
    ICommandHandler<CreateAdditionalSalaryCommand, AdditionalSalaryDto> createPay,
    ICommandHandler<SubmitAdditionalSalaryCommand, AdditionalSalaryDto> submitPay,
    ICommandHandler<CancelAdditionalSalaryCommand, AdditionalSalaryDto> cancelPay,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPayrollNumbers numbers,
    IPayrollUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreatePieceRateCommand, PieceRateDto>, ICommandHandler<UpdatePieceRateCommand, PieceRateDto>, IQueryHandler<ListPieceRatesQuery, IReadOnlyList<PieceRateDto>>,
      ICommandHandler<CreatePieceworkSheetCommand, PieceworkSheetDto>, ICommandHandler<UpdatePieceworkSheetCommand, PieceworkSheetDto>,
      ICommandHandler<SubmitPieceworkSheetCommand, PieceworkSheetDto>, ICommandHandler<CancelPieceworkSheetCommand, PieceworkSheetDto>, ICommandHandler<DeletePieceworkSheetCommand, PieceworkSheetDto>,
      IQueryHandler<GetPieceworkSheetQuery, PieceworkSheetDto>, IQueryHandler<ListPieceworkSheetsQuery, IReadOnlyList<PieceworkSheetDto>>,
      IQueryHandler<SuggestPieceworkQuery, PieceworkSuggestionDto>
{
    public const string Pattern = "PW-.FY.-.#####";
    public const string Component = "Piece Work";
    public const string Abbreviation = "PW";
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    public async Task<Result<PieceRateDto>> Handle(CreatePieceRateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        PieceRate rate;
        try
        {
            rate = PieceRate.Create(command.CompanyId, command.Operation, command.Uom, command.Rate);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DuplicateAsync(rate, cancellationToken).ConfigureAwait(false) is { } duplicate)
        {
            return duplicate;
        }

        rate.CreatedAt = clock.GetUtcNow();
        rate.CreatedBy = currentUser.Username;
        sheets.Add(rate);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(rate);
    }

    public async Task<Result<PieceRateDto>> Handle(UpdatePieceRateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var rate = await sheets.GetRateAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (rate is null || !await access.CanAccessAsync(rate.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Piece rate", command.Id);
        }

        try
        {
            rate.Define(command.Operation, command.Uom, command.Rate, command.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DuplicateAsync(rate, cancellationToken).ConfigureAwait(false) is { } duplicate)
        {
            return duplicate;
        }

        rate.ModifiedAt = clock.GetUtcNow();
        rate.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(rate);
    }

    public async Task<Result<IReadOnlyList<PieceRateDto>>> Handle(ListPieceRatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await sheets.RatesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(r => r.IsActive).ThenBy(r => r.Operation, StringComparer.OrdinalIgnoreCase).Select(ToDto).ToList();
    }

    public async Task<Result<PieceworkSheetDto>> Handle(CreatePieceworkSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var lines = await LinesAsync(command.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        PieceworkSheet sheet;
        try
        {
            sheet = PieceworkSheet.Create(command.CompanyId, command.PayrollDate, lines.Value, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await PaidElsewhereAsync(sheet, cancellationToken).ConfigureAwait(false) is { } twice)
        {
            return twice;
        }

        if (await DocumentLifecycle.AmendAsync(unitOfWork, sheet, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        sheet.AssignName(await numbers.NextAsync(command.CompanyId, PieceworkSheet.Type, Pattern, command.PayrollDate, cancellationToken).ConfigureAwait(false));
        sheet.CreatedAt = clock.GetUtcNow();
        sheet.CreatedBy = currentUser.Username;
        sheets.Add(sheet);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PieceworkSheetDto>> Handle(DeletePieceworkSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Piece-work sheet", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    public async Task<Result<PieceworkSheetDto>> Handle(UpdatePieceworkSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Piece-work sheet", command.Id);
        }

        var lines = await LinesAsync(sheet.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        try
        {
            sheet.SetLines(lines.Value, command.PayrollDate, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await PaidElsewhereAsync(sheet, cancellationToken).ConfigureAwait(false) is { } twice)
        {
            return twice;
        }

        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PieceworkSheetDto>> Handle(SubmitPieceworkSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Piece-work sheet", command.Id);
        }

        if (sheet.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{sheet.Name} is already {sheet.DocStatus.ToString().ToLowerInvariant()}.");
        }

        if (await PaidElsewhereAsync(sheet, cancellationToken).ConfigureAwait(false) is { } twice)
        {
            return twice;
        }

        // Paid as an additional salary: the month's slip takes it into income tax like any other taxable earning.
        var draft = await createPay.Handle(new CreateAdditionalSalaryCommand(sheet.CompanyId, sheet.PostingDate, Component, Abbreviation, nameof(ComponentType.Earning), true,
            sheet.Totals().Select(t => new AdditionalSalaryLineInput(t.EmployeeId, t.Amount, $"{t.Summary} ({sheet.Name})")).ToList(),
            $"Piece work {sheet.Name}"), cancellationToken).ConfigureAwait(false);
        if (draft.IsFailure)
        {
            return draft.Error!;
        }

        var paid = await submitPay.Handle(new SubmitAdditionalSalaryCommand(draft.Value.Id), cancellationToken).ConfigureAwait(false);
        if (paid.IsFailure)
        {
            return paid.Error!;
        }

        sheet.Submit();
        sheet.PaidBy(paid.Value.Id, paid.Value.Number ?? string.Empty);
        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PieceworkSheetDto>> Handle(CancelPieceworkSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Piece-work sheet", command.Id);
        }

        if (sheet.DocStatus != DocStatus.Submitted)
        {
            return Error.Validation("Only a submitted piece-work sheet can be cancelled.");
        }

        if (sheet.AdditionalSalaryId is { } pay)
        {
            var cancelled = await cancelPay.Handle(new CancelAdditionalSalaryCommand(pay), cancellationToken).ConfigureAwait(false);
            if (cancelled.IsFailure)
            {
                return cancelled.Error!; // a slip already pays it
            }
        }

        sheet.Cancel();
        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PieceworkSheetDto>> Handle(GetPieceworkSheetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sheet = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return sheet is null ? Error.NotFound("Piece-work sheet", query.Id) : await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<PieceworkSheetDto>>> Handle(ListPieceworkSheetsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var found = await sheets.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, found, cancellationToken).ConfigureAwait(false);
        return found.OrderByDescending(s => s.PostingDate).ThenByDescending(s => s.Name, StringComparer.Ordinal).Select(s => ToDto(s, links.GetValueOrDefault(s.Id))).ToList();
    }

    public async Task<Result<PieceworkSuggestionDto>> Handle(SuggestPieceworkQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 62)
        {
            return Error.Validation("Choose a period of at most two months.");
        }

        if (!shopFloor.Available)
        {
            return Error.Validation("Manufacturing is not installed: there are no job cards to suggest piece work from; enter the units by hand.");
        }

        var from = new DateTimeOffset(query.From.ToDateTime(TimeOnly.MinValue), Addis);
        var to = new DateTimeOffset(query.To.AddDays(1).ToDateTime(TimeOnly.MinValue), Addis);
        // Units count on the day the log ends (when they were reported done), in the factory's local time.
        var done = (await shopFloor.TimeAsync(query.CompanyId, from, to, cancellationToken).ConfigureAwait(false))
            .Where(t => t.CompletedQty > 0m && t.Operation is not null && t.To > from && t.To <= to)
            .GroupBy(t => (t.EmployeeId, Date: DateOnly.FromDateTime(t.To.ToOffset(Addis).DateTime), Operation: t.Operation!.Trim().ToUpperInvariant()))
            .Select(g => (g.Key.EmployeeId, g.Key.Date, Operation: g.First().Operation!.Trim(), Quantity: g.Sum(t => t.CompletedQty),
                Sources: string.Join(", ", g.Select(t => t.Source).Distinct(StringComparer.Ordinal))))
            .ToList();
        var rates = (await sheets.RatesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(r => r.IsActive).ToList();
        var unrated = done.Where(d => !rates.Any(r => r.Matches(d.Operation))).GroupBy(d => d.Operation, StringComparer.OrdinalIgnoreCase)
            .Select(g => new UnratedOperationDto(g.Key, g.Sum(d => d.Quantity))).ToList();
        var rated = done.Where(d => rates.Any(r => r.Matches(d.Operation))).ToList();
        if (rated.Count == 0)
        {
            return new PieceworkSuggestionDto([], unrated, 0);
        }

        var lines = await LinesAsync(query.CompanyId, rated.Select(d => new PieceworkLineInput(d.EmployeeId, d.Date, d.Operation, d.Quantity, d.Sources)).ToList(), cancellationToken)
            .ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        var others = await NearbySheetsAsync(query.CompanyId, lines.Value, null, cancellationToken).ConfigureAwait(false);
        var fresh = lines.Value.Where(l => !others.Any(s => s.Pays(l))).ToList();
        return new PieceworkSuggestionDto(fresh.Select(ToLineDto).ToList(), unrated, lines.Value.Count - fresh.Count);
    }

    /// <summary>Lines at the active piece rate of each operation.</summary>
    private async Task<Result<List<PieceworkLine>>> LinesAsync(Guid companyId, IReadOnlyList<PieceworkLineInput>? inputs, CancellationToken cancellationToken)
    {
        var rates = (await sheets.RatesAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(r => r.IsActive).ToList();
        var lines = new List<PieceworkLine>();
        var people = new Dictionary<Guid, EmployeeInfo?>();
        foreach (var input in inputs ?? [])
        {
            if (!people.TryGetValue(input.EmployeeId, out var employee))
            {
                people[input.EmployeeId] = employee = await employees.GetAsync(input.EmployeeId, cancellationToken).ConfigureAwait(false);
            }

            if (employee is null || employee.CompanyId != companyId)
            {
                return Error.Validation("Every line needs an employee of this company.");
            }

            if (string.IsNullOrWhiteSpace(input.Operation) || rates.FirstOrDefault(r => r.Matches(input.Operation)) is not { } rate)
            {
                return Error.Validation($"There is no piece rate for \"{input.Operation}\"; add one under Piece rates first.");
            }

            lines.Add(new PieceworkLine(employee.Id, employee.Number, employee.FullName, input.Date, rate.Operation, rate.Uom, input.Quantity, rate.Rate,
                string.IsNullOrWhiteSpace(input.Source) ? null : input.Source.Trim()));
        }

        return lines;
    }

    /// <summary>The sheets (not cancelled, other than <paramref name="except"/>) whose payroll month could pay work of these dates.</summary>
    private async Task<List<PieceworkSheet>> NearbySheetsAsync(Guid companyId, IReadOnlyList<PieceworkLine> lines, Guid? except, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return [];
        }

        var first = lines.Min(l => l.Date);
        var last = lines.Max(l => l.Date).AddDays(400); // work is paid in its month or a later one
        return (await sheets.ListAsync(companyId, first, last, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Id != except && s.DocStatus != DocStatus.Cancelled).ToList();
    }

    private async Task<Error?> PaidElsewhereAsync(PieceworkSheet sheet, CancellationToken cancellationToken)
    {
        var others = await NearbySheetsAsync(sheet.CompanyId, sheet.Lines, sheet.Id, cancellationToken).ConfigureAwait(false);
        foreach (var line in sheet.Lines)
        {
            if (others.FirstOrDefault(s => s.Pays(line)) is { } other)
            {
                return Error.Conflict($"{line.EmployeeName}'s {line.Operation} on {line.Date:yyyy-MM-dd} is already on {other.Name}.");
            }
        }

        return null;
    }

    private async Task<Error?> DuplicateAsync(PieceRate rate, CancellationToken cancellationToken)
    {
        if (!rate.IsActive)
        {
            return null;
        }

        var all = await sheets.RatesAsync(rate.CompanyId, cancellationToken).ConfigureAwait(false);
        return all.Any(r => r.Id != rate.Id && r.IsActive && r.Matches(rate.Operation))
            ? Error.Conflict($"\"{rate.Operation}\" already has an active piece rate; change that one, or make it inactive first.")
            : null;
    }

    private async Task<Result<PieceworkSheetDto>> SaveAsync(PieceworkSheet sheet, CancellationToken cancellationToken)
    {
        sheet.ModifiedAt = clock.GetUtcNow();
        sheet.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PieceworkSheetDto> ToDtoAsync(PieceworkSheet sheet, CancellationToken cancellationToken) =>
        ToDto(sheet, await DocumentLifecycle.LinksAsync(unitOfWork, sheet, cancellationToken).ConfigureAwait(false));

    private async Task<PieceworkSheet?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await sheets.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return sheet is not null && await access.CanAccessAsync(sheet.CompanyId, cancellationToken).ConfigureAwait(false) ? sheet : null;
    }

    private static PieceRateDto ToDto(PieceRate r) => new(r.Id, r.CompanyId, r.Operation, r.Uom, r.Rate, r.IsActive);

    private static PieceworkSheetDto ToDto(PieceworkSheet s, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links) => new(s.Id, s.Name, s.CompanyId, s.PostingDate, s.DocStatus.ToString(), s.Remark,
        s.Lines.Select(ToLineDto).ToList(), s.Total, s.AdditionalSalaryId, s.AdditionalSalaryNumber, s.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);

    private static PieceworkLineDto ToLineDto(PieceworkLine l) => new(l.EmployeeId, l.EmployeeNumber, l.EmployeeName, l.Date, l.Operation, l.Uom, l.Quantity, l.Rate, l.Amount, l.Source);
}
