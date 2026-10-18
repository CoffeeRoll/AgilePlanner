using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Profiles;
using AgilePlanner.Dtos;
using AgilePlanner.PluginSdk;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// The map from a coded message to the wire shape a successful response carries it in.
/// </summary>
public class ApiErrorProfileTests
{
    private static MapperConfiguration Configuration() => new(c => c.AddProfile<ApiErrorProfile>());

    [Fact]
    public void TheConfigurationIsValid() => Configuration().AssertConfigurationIsValid();

    /// <summary>
    /// The arguments are the point: a count that arrived as a string, or a null that went missing,
    /// is a sentence the client writes wrongly.
    /// </summary>
    [Fact]
    public void KeepsTheCodeTheDetailAndEveryArgumentAsItWas()
    {
        var error = new ApiError("cards.outsideProgramEpicDates", "Dates must fall within...",
            ("count", 3), ("start", "2026-01-01"), ("due", null));

        var dto = Configuration().CreateMapper().Map<MessageDto>(error);

        Assert.Equal("cards.outsideProgramEpicDates", dto.Code);
        Assert.Equal("Dates must fall within...", dto.Detail);
        Assert.Equal(3, dto.Args["count"]);
        Assert.Equal("2026-01-01", dto.Args["start"]);
        Assert.True(dto.Args.ContainsKey("due"));
        Assert.Null(dto.Args["due"]);
    }
}
