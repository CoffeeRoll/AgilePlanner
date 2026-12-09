using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Serves plugin frontends: the list of them, and the bundles themselves
/// (Specs/FrontendPlugins.md phase 4).
///
/// Deliberately NOT [Authorize]. The app loads its plugins while booting, before anyone has
/// signed in, and these are static assets of the same kind as the SPA's own JavaScript - which
/// the web container already serves to anyone. What it discloses is which plugins are installed
/// and enabled; that is the same thing the login page's appearance discloses once they load.
/// Plugin DATA stays behind the plugin's own authorized endpoints, which are unaffected.
///
/// Not rate limited either, for the same reason: nginx serves the SPA's own JavaScript to anyone
/// without counting. Asked for before sign-in, these fell under the limit for callers with no
/// user, 60 a minute per address, and one app load asks for a dozen of them with three plugins:
/// a few people behind one address opening the app together spent it, and the app started for
/// them with no plugins and no word of why. The browser tests found it, with several people's
/// browsers on one machine.
/// </summary>
[ApiController]
[DisableRateLimiting]
[Route("api/v1/plugins")]
public class PluginAssetsController(
    PluginGate gate, ILogger<PluginAssetsController> logger, IMapper mapper)
    : PlannerControllerBase
{
    /// <summary>
    /// Written by each plugin's frontend build; see plugin-sdk/build.ts.
    /// </summary>
    private const string ManifestName = "plugin.json";

    /// <summary>
    /// The plugin's frontend lives beside its assembly, so one install unit covers both.
    /// </summary>
    private static string WebDir(LoadedPlugin plugin) => Path.Combine(plugin.Directory, "web");

    private static readonly JsonSerializerOptions ManifestJson =
        new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Every installed, enabled plugin that ships a frontend. Read at page load rather than baked
    /// into the app's build - which is the whole point: a plugin can be added to the volume and
    /// picked up on the next refresh, with no rebuild of the app.
    /// </summary>
    [HttpGet("frontend")]
    public ActionResult<List<FrontendPluginDto>> GetFrontendPlugins()
    {
        var result = new List<FrontendPluginDto>();

        foreach (var plugin in PluginCatalog.Plugins)
        {
            // A backend-only plugin is normal - Triage has no frontend half.
            var manifestPath = Path.Combine(WebDir(plugin), ManifestName);
            if (!System.IO.File.Exists(manifestPath))
            {
                continue;
            }

            // The same switch that turns the backend off turns the frontend off, so a disabled
            // plugin cannot leave its pages and nav items behind.
            if (!gate.IsPluginEnabled(plugin.Name))
            {
                continue;
            }

            FrontendPluginManifest? manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<FrontendPluginManifest>(
                    System.IO.File.ReadAllText(manifestPath), ManifestJson);
            }
            catch (Exception ex)
            {
                // One unreadable manifest must not cost the user every other plugin.
                logger.LogError(ex, "Could not read {Manifest}; plugin frontend skipped.", manifestPath);
                continue;
            }

            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Id) ||
                string.IsNullOrWhiteSpace(manifest.Entry))
            {
                logger.LogError("{Manifest} has no id or entry; plugin frontend skipped.", manifestPath);
                continue;
            }

            var frontend = mapper.Map<FrontendPluginDto>(manifest);
            frontend.Package = plugin.AssemblyName;
            result.Add(frontend);
        }

        return result;
    }

    /// <summary>
    /// The translations every installed, enabled plugin ships, with a frontend or without.
    /// </summary>
    /// <remarks>
    /// A list of its own rather than a field of the frontend list, because a plugin with no frontend
    /// still has words the host shows for it: Triage's card fields. The app loads these before it
    /// constructs any plugin (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
    /// </remarks>
    [HttpGet("translations")]
    public ActionResult<List<PluginTranslationsDto>> GetTranslations()
    {
        var result = new List<PluginTranslationsDto>();
        foreach (var plugin in PluginCatalog.Plugins)
        {
            // Off is off: a disabled plugin's words go with its pages.
            if (!gate.IsPluginEnabled(plugin.Name))
            {
                continue;
            }
            try
            {
                var files = PluginTranslationFiles.Find(plugin);
                if (files.Count == 0)
                {
                    continue;
                }
                result.Add(new PluginTranslationsDto
                {
                    Package = plugin.AssemblyName,
                    Locales = files.ToDictionary(
                        file => file.Key,
                        file => $"/api/v1/plugins/{plugin.AssemblyName}/locales/{file.Key}.json"
                            + $"?v={PluginTranslationFiles.Fingerprint(file.Value)}"),
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // One unreadable folder must not cost every other plugin its words.
                logger.LogError(ex, "Could not read the translations of {Plugin}; skipped.", plugin.Name);
            }
        }
        return result;
    }

    /// <summary>
    /// One of a plugin's translation catalogs. The URL the list above hands out carries the file's
    /// fingerprint, so this can be cached for good, as the bundles are.
    /// </summary>
    [HttpGet("{package}/locales/{locale}.json")]
    public IActionResult GetTranslation(string package, string locale)
    {
        var plugin = PluginCatalog.Plugins.FirstOrDefault(
            p => string.Equals(p.AssemblyName, package, StringComparison.Ordinal));
        if (plugin is null || !gate.IsPluginEnabled(plugin.Name) ||
            !PluginTranslationFiles.Find(plugin).TryGetValue(locale, out var file))
        {
            return NotFound();
        }
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return PhysicalFile(file, "application/json");
    }

    /// <summary>
    /// A file from a plugin's frontend build. The entry imports its own sibling chunks by relative
    /// path, so this serves the whole directory rather than just the entry named in the manifest.
    /// </summary>
    [HttpGet("{id}/web/{**path}")]
    public IActionResult GetAsset(string id, string path)
    {
        var plugin = FindByFrontendId(id);
        if (plugin is null || !gate.IsPluginEnabled(plugin.Name))
        {
            return NotFound();
        }

        var webDir = Path.GetFullPath(WebDir(plugin));
        var file = Path.GetFullPath(Path.Combine(webDir, path));

        // Path traversal: `path` is caller-controlled, and Path.Combine happily accepts "..\..".
        // Comparing the RESOLVED paths is what makes that a 404 rather than a read of any file
        // the API process can see.
        if (!file.StartsWith(webDir + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !System.IO.File.Exists(file))
        {
            return NotFound();
        }

        var contentType = new FileExtensionContentTypeProvider().TryGetContentType(file, out var type)
            ? type
            : "application/octet-stream";

        // Content-hashed filenames, so a change is a new URL and this can never go stale. The
        // manifest above is what points at the current one.
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return PhysicalFile(file, contentType);
    }

    /// <summary>
    /// The plugin whose manifest declares this id. Matched through the manifest rather than by
    /// assuming the id equals the directory name, because the id is the plugin's own to choose.
    /// </summary>
    private static LoadedPlugin? FindByFrontendId(string id)
    {
        foreach (var plugin in PluginCatalog.Plugins)
        {
            var manifestPath = Path.Combine(WebDir(plugin), ManifestName);
            if (!System.IO.File.Exists(manifestPath))
            {
                continue;
            }
            try
            {
                var manifest = JsonSerializer.Deserialize<FrontendPluginManifest>(
                    System.IO.File.ReadAllText(manifestPath), ManifestJson);
                if (string.Equals(manifest?.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return plugin;
                }
            }
            catch
            {
                // Reported already by GetFrontendPlugins; a bad manifest just means no match.
            }
        }
        return null;
    }
}
