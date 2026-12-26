using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProgressiveBotSystem.Services;
using SPTarkov.Server.Web.Utils;

namespace ProgressiveBotSystem.Web;

[AllowAnonymous]
[Route("acidphantasm-progressivebotsystem/preview")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class CharacterPreviewController(CharacterPreviewService preview) : ControllerBase
{
    [HttpGet]
    public IActionResult Availability()
    {
        if (!LocalVisitor.IsLocal(HttpContext))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        return preview.BundlesAvailable ? NoContent() : NotFound();
    }

    [HttpGet("{key}")]
    public async Task<IActionResult> Scene(string key, CancellationToken cancellationToken)
    {
        if (!LocalVisitor.IsLocal(HttpContext))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        var scene = await preview.DecodeAsync(key, cancellationToken);
        return scene is null ? NotFound() : File(scene, "application/gzip");
    }
}
