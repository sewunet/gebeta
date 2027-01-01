namespace Gebeta.Core.Contracts;

/// <summary>A note on a record, as the side panel shows it.</summary>
public sealed record NoteDto(Guid Id, Guid EntityId, string Text, DateTimeOffset At, string? By);

public sealed record WriteNoteRequest(Guid CompanyId, Guid EntityId, string Text);
