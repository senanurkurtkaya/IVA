namespace Iva.Domain.Commands;

/// <summary>IVA'nın açabildiği uygulamaların sabit listesi.</summary>
public static class KnownApps
{
    public const string Calculator = "calculator";

    public static string DisplayName(string appId) => appId switch
    {
        Calculator => "Hesap Makinesi",
        _ => appId
    };
}
