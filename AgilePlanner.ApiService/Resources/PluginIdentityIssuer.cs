using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// The host's sole issuer of <see cref="PluginIdentity"/>. Its constructor is internal to the SDK
/// and made visible to this assembly, so identities can only originate here - a plugin can hand back
/// the identity it was given and nothing else (Specs/PluginDataAccess.md section A).
/// </summary>
internal static class PluginIdentityIssuer
{
    /// <summary>
    /// Issues the identity for a plugin the loader has just instantiated.
    /// </summary>
    public static PluginIdentity Issue(string name, string assemblyName) => new(name, assemblyName);
}
