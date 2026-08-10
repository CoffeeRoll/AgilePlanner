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
        var probeDirs = new[]
        {
            configured,
            Path.Combine(builder.Environment.ContentRootPath, "plugins"),
            Path.Combine(AppContext.BaseDirectory, "plugins"),
        }.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pluginsDir in probeDirs.Where(Directory.Exists))
        {
            foreach (var pluginDir in Directory.GetDirectories(pluginsDir))
            {
                var name = Path.GetFileName(pluginDir);
                if (!seen.Add(name))
                {
                    continue; // already loaded from an earlier probe dir
                }
                LoadPlugin(builder, pluginDir, name, logger);
            }
        }
    }

    private static void LoadPlugin(WebApplicationBuilder builder, string pluginDir, string name, ILogger logger)
    {
        // Convention: the entry assembly is named after its folder.
        var entryDll = Path.Combine(pluginDir, name + ".dll");
        if (!File.Exists(entryDll))
        {
            logger.LogWarning("Plugin folder {Folder} has no {Dll}; skipped.", pluginDir, name + ".dll");
            return;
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
                return;
            }

            var entryTypes = assembly.GetTypes()
                .Where(t => typeof(IAgilePlannerPlugin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                .ToList();
            if (entryTypes.Count == 0)
            {
                logger.LogWarning("Plugin {Name} contains no IAgilePlannerPlugin entry point; skipped.", name);
                return;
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
        }
        catch (Exception ex)
        {
            // One bad plugin must never take the API down.
            logger.LogError(ex, "Failed to load plugin {Name} from {Dir}; skipped.", name, pluginDir);
        }
    }
}

/// <summary>
/// Per-plugin load context: resolves the plugin's own dependencies from its folder (via its
/// deps.json), while contract and framework assemblies defer to the host so types unify.
/// </summary>
internal sealed class PluginLoadContext(string pluginPath)
    : AssemblyLoadContext(Path.GetFileNameWithoutExtension(pluginPath))
{
    private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // The SDK, the framework (Microsoft.*/System.*), and the shared data stack must come from
        // the host's context - a plugin-local copy would create distinct Type identities and break
        // casts. EF Core is Microsoft.* (already covered); Npgsql* is the Npgsql driver + its EF
        // provider, which a data-owning plugin references so `dotnet ef` can build its model, but
        // which must resolve from the host at runtime so DbContext/provider types unify.
        if (assemblyName.Name is "AgilePlanner.PluginSdk" or "AgilePlanner.PluginSdk.Data"
                or "AgilePlanner.Dtos" ||
            assemblyName.Name!.StartsWith("Microsoft.", StringComparison.Ordinal) ||
            assemblyName.Name.StartsWith("System.", StringComparison.Ordinal) ||
            assemblyName.Name.StartsWith("Npgsql", StringComparison.Ordinal))
        {
            return null;
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }
}
