# Packs the contract packages to ./local-feed so a plugin can be built OUT OF TREE against them,
# which is the gate described in Specs/PluginPublishing.md: it either passes or names the hole.
#
# Not a publish. The feed is a folder, gitignored, and regenerated whenever the contract changes.
# See ../AgilePlanner.Plugin.Template for the consumer, and its nuget.config for how it points here.
$ErrorActionPreference = "Stop"
Remove-Item -Recurse -Force ./local-feed -ErrorAction SilentlyContinue
foreach ($p in "AgilePlanner.Dtos", "AgilePlanner.PluginSdk", "AgilePlanner.PluginSdk.Data") {
    dotnet pack "$p/$p.csproj" -c Release -o ./local-feed --nologo
    if ($LASTEXITCODE -ne 0) { throw "pack failed for $p" }
}
Get-ChildItem ./local-feed
