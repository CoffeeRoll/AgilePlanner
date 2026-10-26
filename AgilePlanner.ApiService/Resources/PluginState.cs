using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Which directory holds the live copy of one plugin.
/// </summary>
/// <remarks>
/// A directory NAME, not a path, so a directory can be referenced wherever it happens to sit and
/// nothing ever has to be moved to match a convention. That is what lets a flat layout
/// (<c>&lt;id&gt;/</c>), which an existing install may still have, and the versioned one
/// (<c>&lt;id&gt;@&lt;version&gt;/</c>) coexist with no migration step.
/// </remarks>
public sealed record PluginVersionRef(string Dir, string? Version);

/// <summary>
/// The live version of a plugin, and the one it replaced.
/// </summary>
/// <remarks>
/// <see cref="Previous"/> is retained so a rollback is a pointer swap rather than a re-download.
/// It is also why garbage collection keeps two directories per plugin rather than one.
/// </remarks>
public sealed class PluginStateEntry
{
    public PluginVersionRef? Active { get; set; }
    public PluginVersionRef? Previous { get; set; }
}

/// <summary>
/// The pointer: which directory is live for each installed plugin (Specs/PluginActivation.md).
/// </summary>
/// <remarks>
/// This is the ONLY mutable thing in the plugins directory. Installing writes a new directory and
/// then replaces this file; nothing else on disk changes, and no directory is ever renamed or
/// deleted while the process runs.
///
/// That matters because directory renames are the operation that fails here. Windows refuses to
/// move a directory while anything holds a handle inside it - a loaded assembly, or a virus scanner
/// reading the tens of files an install just wrote - and the previous design's whole install path
/// was built on them. Replacing one small file is a single atomic call and has no such hazard.
///
/// <para>
/// COMPLETENESS IS DEFINED BY THIS FILE, not by what a directory contains. A directory nothing
/// references is not a half-installed plugin, it is garbage. That inversion is what removes the need
/// for staging directories, <c>.installing</c> markers, and the per-step recovery each of them
/// needed.
/// </para>
/// </remarks>
public sealed class PluginState
{
    public const string FileName = "state.json";

    /// <summary>
    /// Schema version of this file, so a later change can be read rather than guessed.
    /// </summary>
    public int Version { get; set; } = 1;

    public Dictionary<string, PluginStateEntry> Plugins { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public static string PathIn(string root) => Path.Combine(root, FileName);

    /// <summary>
    /// Reads the pointer, or synthesises one from what is already on disk.
    /// </summary>
    /// <param name="existed">
    /// False when the file was absent or unreadable and the result was synthesised. Callers that
    /// DELETE things must check this: a synthesised state is a guess, and acting on a guess is how
    /// a working plugin gets collected as garbage.
    /// </param>
    /// <remarks>
    /// Adoption is what makes this change need no migration. On the first start after upgrading,
    /// every existing flat directory is simply taken to be that plugin's active version - nothing is
    /// moved, nothing is renamed, and downgrading to the previous build finds the directories
    /// exactly where it left them.
    /// </remarks>
    public static PluginState ReadOrAdopt(string root, out bool existed, ILogger? logger = null)
    {
        existed = false;
        var path = PathIn(root);

        if (File.Exists(path))
        {
            try
            {
                var read = JsonSerializer.Deserialize<PluginState>(File.ReadAllText(path), Format);
                if (read is not null)
                {
                    existed = true;
                    return read;
                }
                logger?.LogWarning("{File} is empty; treating the directory as unmanaged.", path);
            }
            catch (Exception ex)
            {
                // Adopting is strictly safer than failing: the plugins still load from where they
                // are, and the next install rewrites the file. Throwing here would take the API
                // down over a malformed 200-byte file.
                logger?.LogError(ex, "Could not read {File}; falling back to what is on disk.", path);
            }
        }

        return Adopt(root);
    }

    /// <summary>
    /// Every directory that looks like a plugin becomes its own active entry.
    /// </summary>
    private static PluginState Adopt(string root)
    {
        var state = new PluginState();
        if (!Directory.Exists(root))
        {
            return state;
        }

        foreach (var dir in Directory.GetDirectories(root))
        {
            var name = Path.GetFileName(dir);
            // Only the flat convention is adoptable: the entry assembly is named after the folder.
            // A versioned directory cannot be adopted, because without the pointer there is nothing
            // to say WHICH version was live - and guessing would activate an arbitrary one.
            if (string.IsNullOrEmpty(name) || name.Contains('@'))
            {
                continue;
            }
            if (File.Exists(Path.Combine(dir, name + ".dll")))
            {
                state.Plugins[name] = new PluginStateEntry { Active = new PluginVersionRef(name, null) };
            }
        }
        return state;
    }

    /// <summary>
    /// Replaces the pointer atomically. This is the moment an install takes effect.
    /// </summary>
    /// <remarks>
    /// Written beside the target and then moved over it, so a reader sees the old file or the new
    /// one and never a partial. <see cref="File.Move(string,string,bool)"/> is a single rename;
    /// unlike a DIRECTORY rename it does not care what handles are open elsewhere in the folder,
    /// which is the entire reason activation is a file swap rather than a directory swap.
    /// </remarks>
    public static void Write(string root, PluginState state)
    {
        Directory.CreateDirectory(root);
        var path = PathIn(root);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, Format));
        File.Move(temp, path, overwrite: true);
    }

    public PluginStateEntry? For(string packageId) =>
        Plugins.TryGetValue(packageId, out var entry) ? entry : null;

    /// <summary>
    /// Every directory this state refers to, active or retained. Anything else is garbage.
    /// </summary>
    public IEnumerable<string> ReferencedDirectories()
    {
        foreach (var entry in Plugins.Values)
        {
            if (entry.Active is { Dir: var active })
            {
                yield return active;
            }

            if (entry.Previous is { Dir: var previous })
            {
                yield return previous;
            }
        }
    }
}
