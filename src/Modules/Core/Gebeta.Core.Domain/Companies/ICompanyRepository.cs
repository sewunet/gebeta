namespace Gebeta.Core.Domain.Companies;

/// <summary>Storage for companies. Implemented in Infrastructure.</summary>
public interface ICompanyRepository
{
    Task<Company?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Holds the company until the transaction ends, so that whoever counts its users next waits for this change.</summary>
    Task LockAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string abbreviation, string tin, CancellationToken cancellationToken);
    Task<IReadOnlyList<Company>> ListAsync(CancellationToken cancellationToken);
    void Add(Company company);
}
