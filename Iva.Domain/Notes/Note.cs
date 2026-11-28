namespace Iva.Domain.Notes;

public sealed record Note(Guid Id, string Text, DateTimeOffset CreatedAt);
