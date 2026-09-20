using AgilePlanner.DataAccess.PlannerContext.Data;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Answers "is this service's plugin enabled?" from the system settings, so system admins can
/// toggle plugins with immediate effect (no restart): the provider registry and other plugin
/// consumers filter through this gate per request. Host (built-in) services are always
/// enabled; when settings can't be read, everything stays enabled.
/// </summary>
public class PluginGate(ApplicationDbContext _db)
{
    public const string KeyPrefix = "plugin:";
    public const string KeySuffix = ":enabled";

    private HashSet<string>? _disabled;

    private HashSet<string> Disabled => _disabled ??= LoadDisabled();

    private HashSet<string> LoadDisabled()
    {
        try
        {
            return _db.SystemSettings
                .Where(s => s.Key.StartsWith(KeyPrefix) && s.Key.EndsWith(KeySuffix) && s.Value == "false")
                .Select(s => s.Key)
                .AsEnumerable()
                .Select(k => k[KeyPrefix.Length..^KeySuffix.Length])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return []; // settings unreadable -> fail open, everything enabled
        }
    }

    public bool IsPluginEnabled(string pluginName) => !Disabled.Contains(pluginName);

    /// <summary>
    /// True unless the instance comes from a disabled plugin assembly.
    /// </summary>
    public bool IsEnabled(object service)
    {
        var plugin = PluginCatalog.FindByAssembly(service.GetType().Assembly);
        return plugin is null || IsPluginEnabled(plugin.Name);
    }

    // Per-project layer: a project admin can turn a (system-enabled) plugin off for their
    // project alone. Cached per gate instance (one request), same as the system set.
    private readonly Dictionary<long, HashSet<string>> _projectDisabled = [];

    private HashSet<string> DisabledForProject(long projectId)
    {
        if (_projectDisabled.TryGetValue(projectId, out var cached))
        {
            return cached;
        }
        HashSet<string> set;
        try
        {
            var csv = _db.Projects
                .Where(p => p.Id == projectId)
                .Select(p => p.DisabledPlugins)
                .FirstOrDefault() ?? "";
            set = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            set = []; // unreadable -> fail open
        }
        _projectDisabled[projectId] = set;
        return set;
    }

    public bool IsPluginEnabledForProject(string pluginName, long projectId)
        => IsPluginEnabled(pluginName) && !DisabledForProject(projectId).Contains(pluginName);

    /// <summary>
    /// True unless the instance's plugin is disabled system-wide or for this project.
    /// </summary>
    public bool IsEnabledForProject(object service, long projectId)
    {
        var plugin = PluginCatalog.FindByAssembly(service.GetType().Assembly);
        return plugin is null || IsPluginEnabledForProject(plugin.Name, projectId);
    }
}
