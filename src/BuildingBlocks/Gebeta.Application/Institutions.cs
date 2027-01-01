namespace Gebeta.Application;

/// <summary>
/// One institution (tenant) served by this installation, with databases of its own (docs/institutions.md).
/// A class, not a record: its text must never show the connection strings in a log.
/// </summary>
public sealed class Institution(string key, string name, string mainConnection, string? filesConnection = null, string? authority = null, string? issuer = null,
    string? metadataAddress = null, bool isActive = true, IReadOnlyList<string>? hosts = null, string? clientId = null)
{
    /// <summary>Short and stable: names the sign-in scheme and goes with every message.</summary>
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string MainConnection { get; } = mainConnection;

    /// <summary>Empty: the main database's server and user, with <c>_files</c> after its name.</summary>
    public string? FilesConnection { get; } = filesConnection;

    /// <summary>The institution's own Keycloak realm. Empty when the installation serves one institution.</summary>
    public string? Authority { get; } = authority;

    /// <summary>The issuer its tokens must carry; the authority unless Keycloak is reached by another address inside the network.</summary>
    public string? Issuer { get; } = issuer ?? authority;
    public string? MetadataAddress { get; } = metadataAddress;

    /// <summary>A suspended institution keeps its data but nobody can sign in.</summary>
    public bool IsActive { get; } = isActive;

    /// <summary>Web addresses (host names, lower case) that open this institution's sign-in without asking which one it is.</summary>
    public IReadOnlyList<string> Hosts { get; } = hosts ?? [];

    /// <summary>The web app's client in the realm; empty: the web app's own default (<c>VITE_OIDC_CLIENT_ID</c>).</summary>
    public string? ClientId { get; } = clientId;

    public override string ToString() => Key;
}

/// <summary>Every institution of this installation.</summary>
public interface IInstitutions
{
    /// <summary>True when institutions are configured: then each request, message and job must name one, and there is no default.</summary>
    bool IsMultiple { get; }

    IReadOnlyList<Institution> All { get; }
    IReadOnlyList<Institution> Active { get; }

    /// <summary>The institution with this key, or null. An installation with one institution answers with it whatever the key.</summary>
    Institution? Find(string? key);

    /// <summary>The active institution whose realm issued a token, or null.</summary>
    Institution? FindByIssuer(string? issuer);

    /// <summary>The active institution served at this web address, or null.</summary>
    Institution? FindByHost(string? host);
}

/// <summary>The institution the current request, message or job works for (one per scope). It decides which databases are opened.</summary>
public interface ICurrentInstitution
{
    /// <summary>Null when nothing has said which institution this is.</summary>
    Institution? Value { get; }

    /// <summary>The institution, or an <see cref="InstitutionRequiredException"/>: never a default one.</summary>
    Institution Required { get; }

    /// <summary>Set once, from a verified token or by a background service; a scope never moves to another institution.</summary>
    void Use(Institution institution);
}

/// <summary>The addresses of the pages open to anyone with a code: a table's QR code (/t/) and a letter's (/v/).</summary>
public static class PublicPages
{
    /// <summary>
    /// The part of a public page's address that names the institution, before the code: empty with one institution, <c>alpha/</c> with
    /// several. So a QR code printed by one institution opens its own database, whatever address the installation is reached by.
    /// </summary>
    public static string InstitutionPart(IInstitutions institutions, ICurrentInstitution current)
    {
        ArgumentNullException.ThrowIfNull(institutions);
        ArgumentNullException.ThrowIfNull(current);
        return institutions.IsMultiple ? current.Required.Key + "/" : string.Empty;
    }
}

public sealed class InstitutionRequiredException() : InvalidOperationException("No institution is known here, so no database can be opened.");

public sealed class InstitutionCatalogue : IInstitutions
{
    public InstitutionCatalogue(IEnumerable<Institution> institutions, bool isMultiple)
    {
        All = [.. institutions];
        Active = [.. All.Where(i => i.IsActive)];
        IsMultiple = isMultiple;
    }

    public bool IsMultiple { get; }
    public IReadOnlyList<Institution> All { get; }
    public IReadOnlyList<Institution> Active { get; }

    public Institution? Find(string? key) =>
        IsMultiple ? All.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.Ordinal)) : All.Count == 1 ? All[0] : null;

    public Institution? FindByIssuer(string? issuer) =>
        string.IsNullOrEmpty(issuer) ? null : Active.FirstOrDefault(i => string.Equals(i.Issuer, issuer, StringComparison.Ordinal));

    public Institution? FindByHost(string? host) =>
        string.IsNullOrWhiteSpace(host) ? null : Active.FirstOrDefault(i => i.Hosts.Contains(host.Trim().ToLowerInvariant(), StringComparer.Ordinal));
}

public sealed class CurrentInstitution(IInstitutions institutions) : ICurrentInstitution
{
    private Institution? _chosen;

    public Institution? Value => _chosen ?? (institutions.IsMultiple ? null : institutions.Find(null));

    public Institution Required => Value ?? throw new InstitutionRequiredException();

    public void Use(Institution institution)
    {
        ArgumentNullException.ThrowIfNull(institution);
        if (_chosen is not null && !ReferenceEquals(_chosen, institution))
        {
            throw new InvalidOperationException($"This work already belongs to institution '{_chosen.Key}'; it cannot move to '{institution.Key}'.");
        }

        _chosen = institution;
    }
}
