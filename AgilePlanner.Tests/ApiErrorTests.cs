using AgilePlanner.ApiService.Errors;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgilePlanner.Tests;

/// <summary>
/// Coded errors (Specs/Internationalization.md 8.3): the shape a thrown one reaches the client in,
/// and the codes the web client's catalog has to match.
/// </summary>
/// <remarks>
/// A code missing from the catalog fails quietly: the client shows the server's English instead,
/// which is the point of sending both, and also why nobody would notice. The web client cannot
/// check it itself, because none of its source names an <c>errors.*</c> key; it builds each one from
/// the code a response carries. So the check that each side has the other's codes lives here,
/// beside the factories that declare them.
/// </remarks>
public partial class ApiErrorTests
{
    // ------------------------------------------------------------ the filter

    [Fact]
    public void A_thrown_error_is_answered_with_its_code_beside_the_detail()
    {
        var context = Failed(new ApiErrorException(BannerErrors.SegmentTooLong(500)));

        NewFilter().OnException(context);

        Assert.True(context.ExceptionHandled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("A banner segment may be at most 500 characters.", problem.Detail);
        Assert.Equal("banners.segmentTooLong", problem.Extensions["code"]);
    }

    /// <summary>
    /// Most refusals are about the request, and are a 400. One that is about something else says
    /// which status it is: a card that changed underneath an editor is a conflict.
    /// </summary>
    [Fact]
    public void A_thrown_error_that_names_a_status_is_answered_with_it()
    {
        var context = Failed(new ApiErrorException(CardErrors.ChangedSinceLoaded(), StatusCodes.Status409Conflict));

        NewFilter().OnException(context);

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status409Conflict, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("cards.changedSinceLoaded", problem.Extensions["code"]);
    }

    /// <summary>
    /// Anything else goes on to the handlers after it. An InvalidOperationException in particular is
    /// as likely to be LINQ's "Sequence contains no elements" as a rule, and is not this filter's to
    /// show anybody.
    /// </summary>
    [Fact]
    public void Leaves_every_other_exception_alone()
    {
        var context = Failed(new InvalidOperationException("Sequence contains no elements"));

        NewFilter().OnException(context);

        Assert.False(context.ExceptionHandled);
        Assert.Null(context.Result);
    }

    /// <summary>
    /// What the web client reads (apiError.ts): <c>code</c> and <c>args</c> as members of the body
    /// itself, beside <c>detail</c>.
    /// </summary>
    [Fact]
    public void The_code_and_args_sit_beside_the_detail_in_the_body()
    {
        var context = Failed(new ApiErrorException(BannerErrors.SegmentColor("red")));
        NewFilter().OnException(context);
        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(context.Result).Value);

        using var body = JsonDocument.Parse(JsonSerializer.Serialize(problem, JsonSerializerOptions.Web));

        Assert.Equal("banners.segmentColor", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("red", body.RootElement.GetProperty("args").GetProperty("color").GetString());
        Assert.Equal(
            "Segment color must be a hex value such as #c62828, not red.",
            body.RootElement.GetProperty("detail").GetString());
    }

    // ----------------------------------------------------------- the catalog

    [Fact]
    public void Every_code_has_a_sentence_in_the_web_catalog_and_every_sentence_a_code()
    {
        var codes = DeclaredErrors().Select(e => e.Error.Code).ToHashSet();
        var sentences = CatalogSentences();

        var missing = codes.Except(sentences.Keys).Order().ToList();
        var orphaned = sentences.Keys.Except(codes).Order().ToList();

        Assert.True(missing.Count == 0,
            "These codes have no sentence in the web client's en-US errors.json, so it shows the "
                + "server's English for them: " + string.Join(", ", missing));
        Assert.True(orphaned.Count == 0,
            "These errors.json entries have no code on the server, so nothing ever shows them: "
                + string.Join(", ", orphaned));
    }

    /// <summary>
    /// A sentence naming a value the server does not send prints its placeholder, and a plural sent
    /// no count is one i18next cannot choose a form for.
    /// </summary>
    [Fact]
    public void Every_sentence_is_sent_the_values_it_names()
    {
        var sentences = CatalogSentences();
        var gaps = new List<string>();
        foreach (var (factory, error) in DeclaredErrors())
        {
            if (!sentences.TryGetValue(error.Code, out var forms))
            {
                continue; // The test above reports it.
            }
            var named = forms.SelectMany(f => Placeholder().Matches(f.Text).Select(m => m.Groups[1].Value));
            if (forms.Any(f => f.IsPlural))
            {
                named = named.Append("count");
            }
            gaps.AddRange(named.Distinct()
                .Where(name => !error.Args.ContainsKey(name))
                .Select(name => $"{factory} does not send '{name}'"));
        }

        Assert.True(gaps.Count == 0, string.Join("; ", gaps));
    }

    [Fact]
    public void Every_code_is_dotted_by_area_and_declared_once()
    {
        var declared = DeclaredErrors();
        // A scan that finds nothing passes every check in this class.
        Assert.NotEmpty(declared);

        Assert.All(declared, e => Assert.Matches(@"^[a-z][A-Za-z]*(\.[a-z][A-Za-z0-9]*)+$", e.Error.Code));
        var repeated = declared
            .GroupBy(e => e.Error.Code)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} ({string.Join(", ", g.Select(e => e.Factory))})");
        Assert.Empty(repeated);
    }

    // --------------------------------------------------------------- helpers

    private static ApiErrorExceptionFilter NewFilter() => new(
        new ServiceCollection().AddControllers().Services.BuildServiceProvider()
            .GetRequiredService<ProblemDetailsFactory>());

    private static ExceptionContext Failed(Exception exception) => new(
        new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [])
    {
        Exception = exception,
    };

    /// <summary>
    /// Every factory that returns an <see cref="ApiError"/>, called with stand-in arguments. What is
    /// checked is the code that comes back and the names of the values sent with it, and neither
    /// depends on the values.
    /// </summary>
    private static List<(string Factory, ApiError Error)> DeclaredErrors() =>
        typeof(BannerErrors).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType == typeof(ApiError))
            .Select(m => (
                $"{m.DeclaringType!.Name}.{m.Name}",
                (ApiError)m.Invoke(null, m.GetParameters().Select(p => StandIn(p.ParameterType)).ToArray())!))
            .ToList();

    private static object? StandIn(Type type) =>
        type == typeof(string) ? "x" : type.IsValueType ? Activator.CreateInstance(type) : null;

    /// <summary>
    /// The web client's en-US errors.json by code: one sentence, or a plural's forms. The csproj links
    /// the file in beside the tests.
    /// </summary>
    private static Dictionary<string, List<(string Text, bool IsPlural)>> CatalogSentences()
    {
        using var catalog = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "en-US.errors.json")));
        var entries = new List<(string Key, string Text)>();
        Flatten(catalog.RootElement, "", entries);
        Assert.NotEmpty(entries);

        return entries
            .GroupBy(e => PluralForm().Replace(e.Key, ""))
            .ToDictionary(g => g.Key, g => g.Select(e => (e.Text, PluralForm().IsMatch(e.Key))).ToList());
    }

    private static void Flatten(JsonElement node, string prefix, List<(string Key, string Text)> into)
    {
        foreach (var property in node.EnumerateObject())
        {
            var key = prefix.Length == 0 ? property.Name : $"{prefix}.{property.Name}";
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                Flatten(property.Value, key, into);
            }
            else
            {
                into.Add((key, property.Value.GetString()!));
            }
        }
    }

    /// <summary>
    /// i18next's plural suffixes: a plural is stored as <c>x_one</c> and <c>x_other</c> under one code.
    /// </summary>
    [GeneratedRegex("_(?:zero|one|two|few|many|other)$")]
    private static partial Regex PluralForm();

    /// <summary>
    /// The name of a value a sentence prints: <c>count</c> in <c>{{count}}</c>, <c>start</c> in
    /// <c>{{start, day}}</c>.
    /// </summary>
    [GeneratedRegex(@"\{\{\s*(\w+)")]
    private static partial Regex Placeholder();
}
