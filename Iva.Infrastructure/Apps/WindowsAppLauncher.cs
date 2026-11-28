using System.ComponentModel;
using System.Diagnostics;
using Iva.Application.Abstractions;
using Iva.Domain.Commands;
using Microsoft.Extensions.Logging;

namespace Iva.Infrastructure.Apps;

/// <summary>
/// Yalnızca bu sınıftaki sabit listede bulunan uygulamaları açar. Kullanıcı veya model metni
/// hiçbir zaman dosya adı ya da argüman olarak kullanılmaz; CMD/PowerShell çağrılmaz.
/// </summary>
public sealed class WindowsAppLauncher : IAppLauncher
{
    private static readonly IReadOnlyDictionary<string, string> Executables = new Dictionary<string, string>
    {
        [KnownApps.Calculator] = Path.Combine(Environment.SystemDirectory, "calc.exe")
    };

    private readonly ILogger<WindowsAppLauncher> _logger;

    public WindowsAppLauncher(ILogger<WindowsAppLauncher> logger)
    {
        _logger = logger;
    }

    public Task<LaunchResult> LaunchAsync(string appId, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(new LaunchResult(false, "Bu komut yalnızca Windows'ta çalışır."));
        }

        if (!Executables.TryGetValue(appId, out var exe))
        {
            return Task.FromResult(new LaunchResult(false, "Bu uygulama izin verilen listede değil."));
        }

        if (!File.Exists(exe))
        {
            return Task.FromResult(new LaunchResult(false, $"{exe} bulunamadı."));
        }

        try
        {
            // Windows 10/11'de calc.exe, Hesap Makinesi uygulamasını başlatıp hemen kapanır; bu normaldir.
            using var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            _logger.LogInformation("Uygulama başlatıldı: {AppId} ({Exe})", appId, exe);
            return Task.FromResult(new LaunchResult(true));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Uygulama başlatılamadı: {AppId}", appId);
            return Task.FromResult(new LaunchResult(false, $"Windows başlatmaya izin vermedi: {ex.Message}"));
        }
    }
}
