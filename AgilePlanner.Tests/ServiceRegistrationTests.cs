using AgilePlanner.ApiService.Repositories.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using System.Reflection;
using ApiProgram = AgilePlanner.ApiService.Program;

namespace AgilePlanner.Tests;

/// <summary>
/// The container the API starts with can build every service registered in it, and holds
/// everything a controller asks for.
/// </summary>
/// <remarks>
/// A service is registered by hand, in <c>ServiceRegistration</c>. One that is added to a
/// constructor and never registered compiles, starts, and fails only on the first request that
/// reaches it. These build the same container <c>Program</c> builds, without the plugins, and ask
/// it to check itself.
/// </remarks>
public class ServiceRegistrationTests
{
    [Fact]
    public void Everything_registered_can_be_built()
    {
        using var app = Build();

        Assert.NotNull(app.Services);
    }

    /// <summary>
    /// Controllers are created by MVC, not registered, so the container's own check does not see
    /// what they ask for: in a constructor, or in an action through <c>[FromServices]</c>.
    /// </summary>
    [Fact]
    public void Every_controller_is_given_only_registered_services()
    {
        using var app = Build();
        var registered = app.Services.GetRequiredService<IServiceProviderIsService>();

        var missing = typeof(ApiProgram).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type))
            .SelectMany(type => Injected(type)
                .Where(parameter => !registered.IsService(parameter.ParameterType))
                .Select(parameter => $"{type.Name} asks for {parameter.ParameterType.Name}"))
            .Distinct()
            .ToList();

        Assert.True(missing.Count == 0, "Not registered:\n" + string.Join("\n", missing));
    }

    private static IEnumerable<ParameterInfo> Injected(Type controller)
    {
        var constructors = controller.GetConstructors().SelectMany(c => c.GetParameters());
        var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(method => method.GetParameters())
            .Where(parameter => parameter.IsDefined(typeof(FromServicesAttribute)));
        return constructors.Concat(actions);
    }

    /// <summary>
    /// The check is only worth having if it is switched on. A hosting change that dropped it would
    /// leave the two tests above passing for no reason.
    /// </summary>
    [Fact]
    public void A_service_whose_dependency_is_not_registered_fails_the_build()
    {
        var failure = Assert.Throws<AggregateException>(() =>
            Build(services => services.RemoveAll<ICardRepository>()));

        Assert.Contains(nameof(ICardRepository), failure.Message);
    }

    private static WebApplication Build(Action<IServiceCollection>? change = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Production });
        // Never opened: building the container constructs nothing.
        builder.Configuration["ConnectionStrings:postgresdb"] = "Host=unused";

        ApiProgram.AddCore(builder);
        ApiProgram.AddWeb(builder);
        change?.Invoke(builder.Services);

        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateOnBuild = true;
            options.ValidateScopes = true;
        });
        return builder.Build();
    }
}
