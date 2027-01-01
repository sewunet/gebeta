using System.Text.Json;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Domain.Printing;

/// <summary>
/// How a company's documents look on paper: a saved design for one kind of document (a purchase order, a payment voucher...) or for every document
/// (an empty <see cref="DocumentKind"/>). The design itself is a JSON object read by the web print engine: style, font, colours, paper, letterhead,
/// footer, which parts show and in what order, custom text with fields. It holds text and settings only, never markup, so a design cannot carry a
/// script into a print someone else opens. One design per company and kind is the default.
/// </summary>
public sealed class PrintDesign : Entity
{
    public const int MaxName = 120;
    public const int MaxKind = 60;

    /// <summary>Room for the settings and a small logo (a data URL).</summary>
    public const int MaxDesign = 400_000;

    private PrintDesign()
    {
        Name = string.Empty;
        DocumentKind = string.Empty;
        Design = "{}";
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }

    /// <summary>The document it is for, as the print pages name it (purchase-order, payment...); empty for every document.</summary>
    public string DocumentKind { get; private set; }

    public bool IsDefault { get; private set; }
    public string Design { get; private set; }

    public static Result<PrintDesign> Create(Guid companyId, string? name, string? documentKind, bool isDefault, string? design)
    {
        if (companyId == Guid.Empty)
        {
            return Error.Validation("Choose the company.");
        }

        var created = new PrintDesign { CompanyId = companyId };
        var set = created.Update(name, documentKind, isDefault, design);
        return set.IsFailure ? set.Error! : created;
    }

    public Result Update(string? name, string? documentKind, bool isDefault, string? design)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return Result.Failure(Error.Validation("Give the design a name."));
        }

        if (trimmed.Length > MaxName)
        {
            return Result.Failure(Error.Validation($"The name is longer than {MaxName} characters."));
        }

        var kind = documentKind?.Trim().ToLowerInvariant() ?? string.Empty;
        if (kind.Length > MaxKind || kind.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-')))
        {
            return Result.Failure(Error.Validation("The document is not one Gebeta prints."));
        }

        var body = string.IsNullOrWhiteSpace(design) ? "{}" : design.Trim();
        if (body.Length > MaxDesign)
        {
            return Result.Failure(Error.Validation("The design is too large: use a smaller logo."));
        }

        try
        {
            using var parsed = JsonDocument.Parse(body);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Result.Failure(Error.Validation("The design is not valid."));
            }
        }
        catch (JsonException)
        {
            return Result.Failure(Error.Validation("The design is not valid."));
        }

        Name = trimmed;
        DocumentKind = kind;
        IsDefault = isDefault;
        Design = body;
        return Result.Success();
    }

    /// <summary>Another design of the same company and kind became the default.</summary>
    public void Undefault() => IsDefault = false;
}

public interface IPrintDesignRepository
{
    Task<PrintDesign?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The company's designs; with a kind, those for that kind and those for every document.</summary>
    Task<IReadOnlyList<PrintDesign>> ListAsync(Guid companyId, string? documentKind, CancellationToken cancellationToken);

    Task<IReadOnlyList<PrintDesign>> DefaultsAsync(Guid companyId, string documentKind, CancellationToken cancellationToken);

    void Add(PrintDesign design);

    void Remove(PrintDesign design);
}
