namespace Iva.Domain.Commands;

/// <summary>Kullanıcıdan onay veya ek bilgi beklenen eylem.</summary>
public sealed record PendingAction(CommandKind Kind, string? Argument = null);
