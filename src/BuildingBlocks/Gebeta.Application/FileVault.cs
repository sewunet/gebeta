namespace Gebeta.Application;

/// <summary>
/// The files database, for files a module keeps itself rather than as attachments of a record: pictures of signatures and stamps, final PDFs (provided by
/// Core). The module decides who may have them. It commits on its own: save a file before the record that names it.
/// </summary>
public interface IFileVault
{
    Task<Guid> SaveAsync(byte[] content, CancellationToken cancellationToken);

    Task<byte[]?> ReadAsync(Guid id, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
