namespace Iva.Domain.Conversations;

public enum ChatRole
{
    System,
    User,
    Assistant
}

/// <summary>Sohbetteki tek bir mesaj.</summary>
public sealed record ChatTurn(ChatRole Role, string Content);
