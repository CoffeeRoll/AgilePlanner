using AgilePlanner.ApiService.Profiles;
using AgilePlanner.Profiles;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// Every profile is a valid configuration (Specs/CodeStandards.md 2.4).
/// </summary>
/// <remarks>
/// Validation catches a destination member nothing maps to, which is the failure mode of moving a
/// hand-written converter into a profile: the converter assigns every property itself, so a
/// member the profile does not cover would serialize as null instead of failing.
///
/// Both assemblies, whole: the shared profiles and the API's own. A profile added to either is
/// checked without being named here.
/// </remarks>
public class ProfileConfigurationTests
{
    [Fact]
    public void EveryProfileIsValid() =>
        new MapperConfiguration(c => c.AddMaps(typeof(CardProfile).Assembly, typeof(ApiErrorProfile).Assembly))
            .AssertConfigurationIsValid();
}
