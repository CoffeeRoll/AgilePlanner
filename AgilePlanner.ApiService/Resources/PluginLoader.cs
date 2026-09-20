using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Loads AgilePlanner plugins at startup. Each plugin lives in its own subfolder of a
/// "plugins" directory (probed in the content root - where the dev inner loop drops builds -
/// and next to the binary, for deployments) and is loaded into its own
/// <see cref="AssemblyLoadContext"/>, so plugins can carry their own dependencies without
/// clashing with the host or each other. Every <see cref="IAgilePlannerPlugin"/> found gets
/// <c>ConfigureServices</c> called; a broken plugin is logged and skipped, never fatal.
/// </summary>
public static class PluginLoader
{
    public static void LoadPlugins(WebApplicationBuilder builder)
    {
        using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
        var logger = loggerFactory.CreateLogger("PluginLoader");

        // Plugins:Directory (env Plugins__Directory) is where plugins INSTALLED after the image
        // was built live - a mounted volume in the deployment. It is a separate location rather
        // than a mount over the built-in one on purpose: mounting a volume at /app/plugins would
        // hide every plugin that shipped in the image, which looks like the product losing half
        // its features the moment someone installs an extra plugin.
        //
        // Probed FIRST, so an installed plugin can supersede a shipped one of the same name
        // (`seen` below keeps the first of each) - which is how a fix ships ahead of the image.
        var configured = builder.Configuration["Plugins:Directory"];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The INSTALL directory is read from its pointer file rather than by listing directories
        // (Specs/PluginActivation.md). The pointer names which directory is live for each plugin,
        // which is what allows a directory to carry its version - and what makes every other
        // directory in there invisible. That removes the old hazard where a leftover holding one
        // stray assembly could shadow the copy that shipped in the image: an unreferenced directory
        // is now simply not looked at.
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
        {
            var state = PluginState.ReadOrAdopt(configured!, out _, logger);
            foreach (var (packageId, entry) in state.Plugins)
            {
                if (entry.Active is not { } active || seen.Contains(packageId))
                {
                    continue;
                }
                var pluginDir = Path.Combine(configured!, active.Dir);
                if (!Directory.Exists(pluginDir))
                {
                    // Pointed at something that is not there: an interrupted deployment, or a volume
                    // restored without its contents. Said out loud, because the plugin is otherwise
                    // just silently missing.
                    logger.LogWarning(
                        "{Package} points at {Dir}, which does not exist; skipped.", packageId, pluginDir);
                    continue;
                }
                if (LoadPlugin(builder, pluginDir, packageId, logger))
                {
                    seen.Add(packageId);
                }
            }
        }

        // The plugins that shipped in the image, still found by listing: they have no pointer and
        // need none, because nothing installs or updates them at runtime. An installed plugin of
        // the same name has already claimed the name above, which is how a fix ships ahead of the
        // image.
        var shippedDirs = new[]
        {
            Path.Combine(builder.Environment.ContentRootPath, "plugins"),
            Path.Combine(AppContext.BaseDirectory, "plugins"),
        };
        foreach (var pluginsDir in shippedDirs.Where(Directory.Exists))
        {
            foreach (var pluginDir in Directory.GetDirectories(pluginsDir))
            {
                var name = Path.GetFileName(pluginDir);
                if (seen.Contains(name))
                {
                    continue; // already loaded from the install directory or an earlier probe
                }
                // Only a SUCCESSFUL load claims the name. An installed copy that fails - a partial
                // download, a build against a contract this host no longer provides - must not
                // shadow the working one that shipped in the image. Marking the name before
                // trying meant one bad install made a plugin disappear entirely.
                if (LoadPlugin(builder, pluginDir, name, logger))
                {
                    seen.Add(name);
                }
            }
        }
    }

    /// <summary>
    /// Loads one plugin folder. Returns false when it did not load, so the caller can
    /// fall back to another copy of the same plugin rather than leaving it missing.
    /// </summary>
    private static bool LoadPlugin(WebApplicationBuilder builder, string pluginDir, string name, ILogger logger)
    {
        // Convention: the entry assembly is named after its folder.
        var entryDll = Path.Combine(pluginDir, name + ".dll");
        if (!File.Exists(entryDll))
        {
            logger.LogWarning("Plugin folder {Folder} has no {Dll}; skipped.", pluginDir, name + ".dll");
            return false;
        }

        try
        {
            var context = new PluginLoadContext(entryDll);
            var assembly = context.LoadFromAssemblyName(new AssemblyName(name));

            // Before touching its types: the contract assemblies are resolved from the HOST, so a
            // plugin compiled against a different version loads without complaint and fails later,
            // mid-request, somewhere that looks unrelated. Checked here, it is one log line.
            var skew = PluginContractVersions.FindSkew(
                assembly.GetReferencedAssemblies(), PluginContractVersions.HostVersionOf);
            if (skew is not null)
            {
                logger.LogError("Plugin {Name} {Skew}; skipped. Rebuild it against this host's SDK.",
                    name, skew);
                return false;
            }

            var entryTypes = assembly.GetTypes()
                .Where(t => typeof(IAgilePlannerPlugin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                .ToList();
            if (entryTypes.Count == 0)
            {
                logger.LogWarning("Plugin {Name} contains no IAgilePlannerPlugin entry point; skipped.", name);
                return false;
            }

            foreach (var type in entryTypes)
            {
                var plugin = (IAgilePlannerPlugin)Activator.CreateInstance(type)!;

                // The loader is the ONLY issuer of plugin identities: a plugin that could mint its
                // own could borrow another's grants (Specs/PluginDataAccess.md section A). Plugins needing
                // core data access implement IAgilePlannerPluginWithContext to receive it; the rest
                // keep the original entry point.
                if (plugin is IAgilePlannerPluginWithContext withContext)
                {
                    var identity = PluginIdentityIssuer.Issue(plugin.Name, assembly.GetName().Name ?? name);
                    withContext.ConfigureServices(
                        new PluginSetupContext(builder.Services, builder.Configuration, identity));
                }
                else
                {
                    plugin.ConfigureServices(builder.Services, builder.Configuration);
                }

                // Catalogued so the system-settings page can list it and the PluginGate can
                // map its services back to it for enable/disable. The capability manifest (when
                // declared) rides along: it is what the approval UI shows and the ceiling grants
                // are clamped to.
                PluginCatalog.Register(
                    plugin.Name,
                    assembly,
                    pluginDir,
                    (plugin as IPluginCapabilityDeclaration)?.Capabilities,
                    (plugin as IPluginSettingsDeclaration)?.Settings);
                logger.LogInformation("Loaded plugin '{Plugin}' from {Dir}", plugin.Name, pluginDir);
            }
            return true;
        }
        catch (Exception ex)
        {
            // One bad plugin must never take the API down.
            logger.LogError(ex, "Failed to load plugin {Name} from {Dir}; skipped.", name, pluginDir);
        }

        return false;
    }
}
