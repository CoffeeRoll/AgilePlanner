using System;
using System.Text;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Derives a plugin's PostgreSQL schema name AUTOMATICALLY from its assembly identity, so plugin
/// authors never pick a schema string and cannot collide with another plugin. The result is:
/// <list type="bullet">
///   <item><b>stable</b> - derived from the (immutable) assembly name, not a per-process random,
///     so it survives restarts and never orphans the plugin's data;</item>
///   <item><b>unique</b> - a readable, sanitized prefix (identifiable in psql) plus a stable
///     short hash of the full assembly name, so even names that sanitize alike stay distinct;</item>
///   <item><b>a valid PG identifier</b> - lowercase, letter-led, <=63 chars.</item>
/// </list>
/// e.g. <c>AgilePlanner.Plugins.MyFeature</c> -> <c>agileplanner_plugins_myfeature_1a2b3c4d</c>.
/// Always derive it from the <b>concrete DbContext type</b> (never <c>GetType()</c>, which may be an
/// EF proxy in a different assembly), so the three call sites that must agree - OnModelCreating's
/// <c>HasDefaultSchema</c>, the design-time factory, and <see cref="PluginDatabase.AddPluginDbContext{T}"/>
/// - compute the identical name. The name is baked into generated migrations, so they MUST match.
/// </summary>
public static class PluginSchema
{
    /// <summary>
    /// The schema name for a plugin, taken from the assembly its DbContext lives in.
    /// </summary>
    /// <remarks>
    /// Pass the CONCRETE context type. <c>GetType()</c> on a live instance can hand back an EF
    /// proxy from a different assembly, which yields a different schema name and therefore a
    /// migration that targets a schema nothing reads.
    /// </remarks>
    public static string For(Type contextType) => For(contextType.Assembly.GetName().Name ?? contextType.Name);

    /// <summary>
    /// The schema name for an assembly name, for callers that have the string but not the type
    /// (a design-time factory, for instance).
    /// </summary>
    public static string For(string assemblyName)
    {
        var sb = new StringBuilder(assemblyName.Length);
        var prev = '\0';
        foreach (var ch in assemblyName.ToLowerInvariant())
        {
            var c = char.IsLetterOrDigit(ch) ? ch : '_';
            if (c == '_' && prev == '_')
            {
                continue; // collapse runs of separators
            }
            sb.Append(c);
            prev = c;
        }
        var prefix = sb.ToString().Trim('_');
        if (prefix.Length == 0 || char.IsDigit(prefix[0]))
        {
            prefix = "p_" + prefix; // PG identifiers must not start with a digit
        }

        var hash = ShortHash(assemblyName);
        const int max = 63;          // PG identifier byte limit
        const int suffix = 1 + 8;    // "_" + 8 hex chars
        if (prefix.Length > max - suffix)
        {
            prefix = prefix[..(max - suffix)];
        }
        return $"{prefix}_{hash}";
    }

    /// <summary>
    /// Stable 32-bit FNV-1a as 8 hex chars - deterministic across processes (unlike
    /// <see cref="string.GetHashCode()"/>). Must stay byte-stable: it is baked into migrations.
    /// </summary>
    private static string ShortHash(string s)
    {
        ulong h = 1469598103934665603UL;
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            h ^= b;
            h *= 1099511628211UL;
        }
        return (h & 0xFFFFFFFFUL).ToString("x8");
    }
}
