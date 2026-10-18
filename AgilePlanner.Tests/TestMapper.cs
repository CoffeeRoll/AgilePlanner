using AgilePlanner.ApiService.Profiles;
using AgilePlanner.Profiles;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// A mapper built from the real profiles, for tests that construct a service directly.
/// </summary>
/// <remarks>
/// Loading both profile assemblies, AgilePlanner.Profiles and the API's own, rather than the one
/// profile a test happens to need is deliberate: it is the configuration the API actually runs, so
/// a profile that is broken or missing fails here instead of passing under a hand-picked subset.
/// </remarks>
internal static class TestMapper
{
    internal static IMapper Instance { get; } =
        new MapperConfiguration(c => c.AddMaps(typeof(CardProfile).Assembly, typeof(ApiErrorProfile).Assembly))
            .CreateMapper();
}
