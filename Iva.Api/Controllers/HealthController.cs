using Iva.Infrastructure.Configuration;
using Microsoft.AspNetCore.Mvc;

namespace Iva.Api.Controllers;

/// <summary>Yerel bileşenlerin durumunu gösterir: GET /api/health</summary>
[ApiController]
[Route("api/[controller]")]
public class HealthController : ControllerBase
{
    private readonly LocalComponentChecker _checker;

    public HealthController(LocalComponentChecker checker)
    {
        _checker = checker;
    }

    [HttpGet]
    public async Task<ActionResult<LocalComponentStatus>> Get(CancellationToken cancellationToken) =>
        Ok(await _checker.CheckAsync(cancellationToken));
}
