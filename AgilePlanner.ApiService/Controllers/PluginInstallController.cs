using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Browsing and installing plugins from the configured feed (Specs/FrontendPlugins.md phase 5).
///
/// <para>
/// <b>System administrators only, and not merely for tidiness.</b> Installing a plugin puts an
/// assembly on disk that the API loads into its own process at the next restart, with the host's
/// permissions. That is the most consequential thing this API can be asked to do, so it sits
/// behind the same check that approves what a plugin may touch — and the feed it installs from is
/// deployment configuration, never something a caller supplies.
/// </para>
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/system/plugins")]
public class PluginInstallController(PluginInstaller _installer) : PlannerControllerBase
{
    /// <summary>What the feed offers, and which of it is already installed.</summary>
    [HttpGet("available")]
    public async Task<IActionResult> Available([FromQuery] string? q, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await _installer.SearchAsync(q, ct));
    }

    /// <summary>
    /// Installs a plugin, or upgrades one already present.
    ///
    /// Returns 200 with what happened rather than 201: the interesting part is not that a resource
    /// was created but that the frontend works now and the backend works after a restart, and the
    /// caller has to be told the second half.
    /// </summary>
    [HttpPost("install")]
    public async Task<IActionResult> Install([FromBody] InstallPluginRequest request, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(request.PackageId))
        {
            return BadRequest(new { message = "A package id is required." });
        }

        var result = await _installer.InstallAsync(request.PackageId, request.Version, ct);
        return result.Installed
            ? Ok(new { installed = true, version = result.Version, message = result.Message, restartRequired = true })
            : BadRequest(new { installed = false, message = result.Message });
    }

    public sealed class InstallPluginRequest
    {
        public string PackageId { get; set; } = string.Empty;

        /// <summary>Omit for the newest the feed has.</summary>
        public string? Version { get; set; }
    }
}
