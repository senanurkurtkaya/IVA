namespace Iva.Application.Abstractions;

public sealed record LaunchResult(bool Success, string? Error = null);

/// <summary>Yalnızca önceden tanımlı uygulama kimliklerini açar; serbest komut çalıştırmaz.</summary>
public interface IAppLauncher
{
    Task<LaunchResult> LaunchAsync(string appId, CancellationToken cancellationToken = default);
}
