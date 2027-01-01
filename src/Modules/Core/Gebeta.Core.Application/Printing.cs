using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Printing;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Printing;

public sealed record ListPrintDesignsQuery(Guid CompanyId, string? DocumentKind) : IQuery<IReadOnlyList<PrintDesignDto>>;

public sealed record GetPrintDesignQuery(Guid Id) : IQuery<PrintDesignDto>;

public sealed record CreatePrintDesignCommand(Guid CompanyId, string Name, string? DocumentKind, bool IsDefault, string Design) : ICommand<PrintDesignDto>;

public sealed record UpdatePrintDesignCommand(Guid Id, string Name, string? DocumentKind, bool IsDefault, string Design) : ICommand<PrintDesignDto>;

public sealed record DeletePrintDesignCommand(Guid Id) : ICommand<PrintDesignDto>;

/// <summary>
/// Print designs. Anyone with access to the company reads them (a print page needs its design); keeping them needs the print-design rights, checked
/// at the endpoint. Making one the default takes the default from the company's other design for the same document.
/// </summary>
public sealed class PrintDesignHandler(IPrintDesignRepository designs, ICompanyAccess access, ICurrentUser currentUser, Companies.ICoreUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<ListPrintDesignsQuery, IReadOnlyList<PrintDesignDto>>, IQueryHandler<GetPrintDesignQuery, PrintDesignDto>,
        ICommandHandler<CreatePrintDesignCommand, PrintDesignDto>, ICommandHandler<UpdatePrintDesignCommand, PrintDesignDto>,
        ICommandHandler<DeletePrintDesignCommand, PrintDesignDto>
{
    public async Task<Result<IReadOnlyList<PrintDesignDto>>> Handle(ListPrintDesignsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var kind = string.IsNullOrWhiteSpace(query.DocumentKind) ? null : query.DocumentKind.Trim().ToLowerInvariant();
        return Result.Success<IReadOnlyList<PrintDesignDto>>(
            (await designs.ListAsync(query.CompanyId, kind, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    public async Task<Result<PrintDesignDto>> Handle(GetPrintDesignQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var design = await FindAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return design is null ? Error.NotFound("PrintDesign", query.Id) : ToDto(design);
    }

    public async Task<Result<PrintDesignDto>> Handle(CreatePrintDesignCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var created = PrintDesign.Create(command.CompanyId, command.Name, command.DocumentKind, command.IsDefault, command.Design);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var design = created.Value;
        design.CreatedAt = clock.GetUtcNow();
        design.CreatedBy = currentUser.Username;
        await TakeDefaultAsync(design, cancellationToken).ConfigureAwait(false);
        designs.Add(design);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(design);
    }

    public async Task<Result<PrintDesignDto>> Handle(UpdatePrintDesignCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var design = await FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (design is null)
        {
            return Error.NotFound("PrintDesign", command.Id);
        }

        var updated = design.Update(command.Name, command.DocumentKind, command.IsDefault, command.Design);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        design.ModifiedAt = clock.GetUtcNow();
        design.ModifiedBy = currentUser.Username;
        await TakeDefaultAsync(design, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(design);
    }

    public async Task<Result<PrintDesignDto>> Handle(DeletePrintDesignCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var design = await FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (design is null)
        {
            return Error.NotFound("PrintDesign", command.Id);
        }

        designs.Remove(design);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(design);
    }

    /// <summary>A design of a company the user cannot reach is not found, the same as one that does not exist.</summary>
    private async Task<PrintDesign?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var design = await designs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return design is not null && await access.CanAccessAsync(design.CompanyId, cancellationToken).ConfigureAwait(false) ? design : null;
    }

    private async Task TakeDefaultAsync(PrintDesign design, CancellationToken cancellationToken)
    {
        if (!design.IsDefault)
        {
            return;
        }

        foreach (var other in await designs.DefaultsAsync(design.CompanyId, design.DocumentKind, cancellationToken).ConfigureAwait(false))
        {
            if (other.Id != design.Id)
            {
                other.Undefault();
            }
        }
    }

    private static PrintDesignDto ToDto(PrintDesign d) =>
        new(d.Id, d.CompanyId, d.Name, d.DocumentKind, d.IsDefault, d.Design, d.ModifiedAt ?? d.CreatedAt, d.ModifiedBy ?? d.CreatedBy);
}
