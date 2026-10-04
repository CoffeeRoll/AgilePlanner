# Packs the contract packages to the SHARED workspace feed, so a plugin can be built out of tree
# against them — the gate described in Specs/PluginPublishing.md.
#
# ../local-feed is outside every repository on purpose: the plugins repo and the template repo
# consume it exactly as a third party will consume a real feed, rather than reaching into this
# one. Not a publish; regenerate it whenever the contract changes.
$ErrorActionPreference = "Stop"
$feed = "../local-feed/nuget"
New-Item -ItemType Directory -Force $feed | Out-Null
Remove-Item -Force "$feed/*.nupkg" -ErrorAction SilentlyContinue
# PluginSdk.Testing is here because its own csproj says it is "published alongside the SDK it
# fakes, and versioned with it" - and it was neither, so a plugin author following the testing
# guidance in PLUGINS.md had nothing to restore.
foreach ($p in "AgilePlanner.Dtos", "AgilePlanner.PluginSdk", "AgilePlanner.PluginSdk.Data",
               "AgilePlanner.PluginSdk.Testing") {
    dotnet pack "$p/$p.csproj" -c Release -o $feed --nologo
    if ($LASTEXITCODE -ne 0) { throw "pack failed for $p" }
}
Get-ChildItem $feed
