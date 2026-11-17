using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Plugins;
using AgilePlanner.PluginSdk;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// One plugin setting, as a settings page is sent it: the field's declaration and its value.
/// </summary>
public class PluginSettingsProfile : Profile
{
    public PluginSettingsProfile()
    {
        CreateMap<PluginSettingsStore.ResolvedSetting, PluginSettingFieldDto>()
            .ForMember(d => d.Key, o => o.MapFrom(r => r.Field.Key))
            .ForMember(d => d.Label, o => o.MapFrom(r => r.Field.Label))
            .ForMember(d => d.Kind, o => o.MapFrom(r => r.Field.Kind.ToString()))
            .ForMember(d => d.Scope, o => o.MapFrom(r => r.Field.Scope.ToString()))
            .ForMember(d => d.Required, o => o.MapFrom(r => r.Field.Required))
            .ForMember(d => d.Help, o => o.MapFrom(r => r.Field.Help))
            .ForMember(d => d.Options, o => o.MapFrom(r => r.Field.Options))
            // A secret's value never leaves the server, whatever the caller's role. There is
            // no admin screen that needs to display a stored credential, and every one that
            // does it becomes a way to read it back out.
            .ForMember(d => d.Value,
                o => o.MapFrom(r => r.Field.Kind == PluginSettingKind.Secret ? null : r.Value))
            .ForMember(d => d.HasValue, o => o.MapFrom(r => !string.IsNullOrEmpty(r.Value)))
            .ForMember(d => d.Source, o => o.MapFrom(r => r.Source.ToString()))
            // Depends on which page is asking, the system's or one project's.
            .ForMember(d => d.IsOverridden, o => o.Ignore());
    }
}
