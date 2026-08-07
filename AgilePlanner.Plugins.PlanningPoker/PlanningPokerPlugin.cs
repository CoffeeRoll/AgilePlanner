using AgilePlanner.Plugins.PlanningPoker.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgilePlanner.Plugins.PlanningPoker;

/// <summary>
/// Planning poker as a FEATURE plugin (Specs/PlanningPoker.md): the estimation ceremony is not part
/// of the planning domain, so it ships as a drop-in plugin owning its own Postgres schema,
/// repositories, service, DTOs, and controller (api/v1/poker/sessions, discovered via MVC
/// application parts). Core has no compile-time knowledge of poker; the three touch-points on core
/// data go through the SDK's narrow seams (IWorkItemAccess, IEstimateWriter, IUserDirectory).
/// </summary>
/// <remarks>The plugin <b>Name</b> is the per-project enable/disable key: turning "Planning poker"
/// off for a project (Project settings → Plugins) hides its nav item and refuses its endpoints.
/// It replaced the old core <c>Project.EnablePoker</c> column.</remarks>
public sealed class PlanningPokerPlugin : IAgilePlannerPlugin, IPluginCapabilityDeclaration
{
    /// <summary>Also the per-project gate key — see the frontend plugin's nav item, which hides
    /// itself when this name appears in the project's disabled-plugins list.</summary>
    public const string PluginName = "Planning poker";

    public string Name => PluginName;

    /// <summary>
    /// What poker needs of core work items: read the task being pointed, and write the agreed
    /// estimate back. Nothing else — it never transitions, assigns, or deletes. There is always a
    /// facilitator driving the room, so it never needs to act without a user.
    /// </summary>
    public PluginCapabilityManifest Capabilities => new()
    {
        Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
        RequiresSystemActor = false,
        Rationale = "Shows the task being estimated and writes the agreed story points to it.",
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Auto-derived schema + self-migration (advisory lock + readiness + fail-safe).
        services.AddPluginDbContext<PokerDbContext>();

        services.AddScoped<IPokerSessionRepository, PokerSessionRepository>();
        services.AddScoped<IPokerVoteRepository, PokerVoteRepository>();
        services.AddScoped<IPlanningPokerService, PlanningPokerService>();
    }
}
