using System.Text.Json;
using Iva.Infrastructure.Configuration;
using Microsoft.AspNetCore.Mvc;

namespace Iva.Api.Controllers;

/// <summary>
/// "IVA" ses profilini saklar: kullanıcının "IVA" deyişinden çıkarılan ses parmak izleri (MFCC şablonları).
/// Ses kaydının kendisi değil, yalnızca sayısal özellikler saklanır. Dosya: %LOCALAPPDATA%\IVA\wake-profile.json
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class WakeController : ControllerBase
{
    private const long MaxProfileBytes = 2_000_000;
    private static readonly SemaphoreSlim FileLock = new(1, 1);

    private static string ProfilePath => IvaPaths.Resolve("wake-profile.json");

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        if (!System.IO.File.Exists(ProfilePath))
        {
            return NoContent();
        }

        var json = await System.IO.File.ReadAllTextAsync(ProfilePath, cancellationToken);
        return Content(json, "application/json");
    }

    [HttpPut("profile")]
    [RequestSizeLimit(MaxProfileBytes)]
    public async Task<IActionResult> SaveProfile([FromBody] JsonElement profile, CancellationToken cancellationToken)
    {
        if (profile.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("templates", out var templates) ||
            templates.ValueKind != JsonValueKind.Array ||
            templates.GetArrayLength() == 0 ||
            !profile.TryGetProperty("threshold", out var threshold) ||
            threshold.ValueKind != JsonValueKind.Number)
        {
            return BadRequest(new { error = "Geçersiz ses profili." });
        }

        await FileLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath)!);
            var temp = ProfilePath + ".tmp";
            await System.IO.File.WriteAllTextAsync(temp, profile.GetRawText(), cancellationToken);
            System.IO.File.Move(temp, ProfilePath, overwrite: true);
        }
        finally
        {
            FileLock.Release();
        }

        return NoContent();
    }

    [HttpDelete("profile")]
    public IActionResult DeleteProfile()
    {
        if (System.IO.File.Exists(ProfilePath))
        {
            System.IO.File.Delete(ProfilePath);
        }

        return NoContent();
    }
}
