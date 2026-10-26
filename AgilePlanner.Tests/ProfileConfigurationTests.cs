using AgilePlanner.Profiles;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// The profiles that replaced hand-written converters are valid configurations
/// (Specs/CodeStandards.md 2.4).
/// </summary>
/// <remarks>
/// Validation catches a destination member nothing maps to, which is the failure mode of moving a
/// hand-written converter into a profile: the converter assigns every property itself, so a
/// member the profile does not cover would serialize as null instead of failing.
///
/// Scoped to these profiles rather than the whole assembly deliberately. The older profiles do not
/// pass AssertConfigurationIsValid, because they rely on AutoMapper leaving unlisted members alone
/// rather than ignoring them explicitly - both the enrichment members on Card -> CardDto and the
/// service-populated columns on maps like CreateBoardDto -> Board. Making the assembly-wide
/// assertion pass is a worthwhile change and a separate one; asserting it here before that work is
/// done would just mean a red suite.
/// </remarks>
public class ProfileConfigurationTests
{
    [Fact]
    public void EveryProfileIsValid() =>
        new MapperConfiguration(c => c.AddMaps(typeof(CardProfile).Assembly))
            .AssertConfigurationIsValid();
}
