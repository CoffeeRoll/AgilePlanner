using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Profiles;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// The catalog mappings.
/// </summary>
/// <remarks>
/// A mapping is configuration, so a mistake in one is a runtime failure rather than a compile
/// error: a renamed property silently maps to null and reaches the browser as a blank field. This
/// matters more than usual here because the fields being mapped are what an administrator reads
/// before agreeing to run someone else's code.
/// </remarks>
public class PluginCatalogProfileTests
{
    private static IMapper NewMapper()
    {
        return Configuration().CreateMapper();
    }

    /// <summary>
    /// With the coded-message map beside it, as the API loads them: a version's incompatibility
    /// reason is an ApiError, and that profile is where it becomes a MessageDto.
    /// </summary>
    private static MapperConfiguration Configuration()
    {
        return new MapperConfiguration(c =>
        {
            c.AddProfile<PluginCatalogProfile>();
            c.AddProfile<ApiErrorProfile>();
        });
    }

    [Fact]
    public void TheConfigurationIsValid()
    {
        // Catches the whole class of mistake by itself: any destination member without a source
        // fails here rather than arriving as null on a screen.
        Configuration().AssertConfigurationIsValid();
    }

    /// <summary>
    /// One reason, sent in both forms, so neither can say something the other does not.
    /// </summary>
    [Fact]
    public void AnIncompatibleVersionCarriesItsReasonInEnglishAndCoded()
    {
        var reason = PluginErrors.SdkNewer("Triage", "2.0.0", 4, 3);
        var version = new PluginCatalogReader.CatalogVersion(
            "2.0.0", "^4", Compatible: false, IncompatibleReason: reason,
            License: null, LicenseUrl: null, Integrity: null, HasFrontend: false, OwnsTables: false,
            Deprecated: false, new PluginCatalogReader.CatalogCapabilities([], [], false, null));

        var dto = NewMapper().Map<PluginVersionDto>(version);

        Assert.Equal(reason.Detail, dto.IncompatibleReason);
        Assert.Equal("plugins.sdkNewer", dto.IncompatibleReasonCoded?.Code);
        Assert.Equal(4, dto.IncompatibleReasonCoded!.Args["wanted"]);
    }

    [Fact]
    public void FlattensCapabilitiesOntoTheWireShape()
    {
        var version = new PluginCatalogReader.CatalogVersion(
            "1.0.1", "^1", Compatible: true, IncompatibleReason: null,
            License: "Apache-2.0", LicenseUrl: "https://example/LICENSE",
            Integrity: "sha384-abc", HasFrontend: true, OwnsTables: false, Deprecated: false,
            new PluginCatalogReader.CatalogCapabilities(
                ["graph:write"], ["graph:read"], RequiresSystemActor: true, "Because."));

        var dto = NewMapper().Map<PluginVersionDto>(version);

        Assert.Equal("1.0.1", dto.Version);
        Assert.Equal("Apache-2.0", dto.License);
        // The nested record flattens: the browser renders one list of chips.
        Assert.Equal(["graph:write"], dto.RequiredCapabilities);
        Assert.Equal(["graph:read"], dto.OptionalCapabilities);
        Assert.True(dto.RequiresSystemActor);
        Assert.Equal("Because.", dto.CapabilityRationale);
    }

    [Fact]
    public void CarriesWhetherACatalogIsTheDeploymentsOwn()
    {
        var source = new PluginCatalogReader.CatalogSource(
            "https://example/catalog.json", "Example", "Publisher", Read: true, Error: null, Locked: true);

        var dto = NewMapper().Map<PluginCatalogSourceDto>(source);

        // Locked decides whether the UI offers to remove it. Mapping it wrong would offer to
        // delete something the app cannot delete.
        Assert.True(dto.Locked);
        Assert.Equal("Example", dto.Name);
    }
}
