using AgilePlanner.ApiService.Errors;
using AgilePlanner.Dtos;
using AgilePlanner.PluginSdk;
using AutoMapper;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// A coded message, for the responses that carry one as data rather than as a refusal.
/// </summary>
/// <remarks>
/// Here rather than in AgilePlanner.Profiles because ApiError is a plugin SDK type, and that
/// assembly maps domain entities (Specs/CodeStandards.md 2.2), as ResourceDescriptorProfile says.
/// </remarks>
public class ApiErrorProfile : Profile
{
    public ApiErrorProfile()
    {
        // Copied as they are. The values are already what the client reads (numbers, ISO dates,
        // names), so there is nothing to convert, only a read-only view to make a list of.
        CreateMap<ApiError, MessageDto>()
            .ForMember(d => d.Args, o => o.MapFrom(s => new Dictionary<string, object?>(s.Args)));
    }
}
