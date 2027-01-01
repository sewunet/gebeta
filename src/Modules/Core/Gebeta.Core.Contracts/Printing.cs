namespace Gebeta.Core.Contracts;

/// <summary>A print design: <see cref="Design"/> is the JSON object the web print engine reads. An empty kind is for every document.</summary>
public sealed record PrintDesignDto(Guid Id, Guid CompanyId, string Name, string DocumentKind, bool IsDefault, string Design, DateTimeOffset? ModifiedAt, string? ModifiedBy);

public sealed record PrintDesignBody(string Name, string? DocumentKind, bool IsDefault, string Design);
