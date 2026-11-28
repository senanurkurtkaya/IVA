namespace Iva.Infrastructure.Configuration;

/// <summary>
/// IVA'nın yerel veri klasörü. Varsayılan: %LOCALAPPDATA%\IVA (ör. C:\Users\ad\AppData\Local\IVA).
/// IVA_DATA_DIR ortam değişkeniyle değiştirilebilir. Göreli ayar yolları bu klasöre göre çözülür.
/// </summary>
public static class IvaPaths
{
    public static string DataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("IVA_DATA_DIR");
            return string.IsNullOrWhiteSpace(custom)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IVA")
                : Path.GetFullPath(custom);
        }
    }

    public static string Resolve(string path) =>
        Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(DataDirectory, path));
}
