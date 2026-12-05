using AutoMapper;
using System.Reflection;
using System.Reflection.Emit;
using ApiProgram = AgilePlanner.ApiService.Program;

namespace AgilePlanner.Tests;

/// <summary>
/// Nothing in the API builds a DTO by hand unless it is listed here, with the reason.
/// </summary>
/// <remarks>
/// Specs/CodeStandards.md section 2 sends every conversion through an AutoMapper profile. Nothing
/// about writing <c>new SomethingDto { ... }</c> in a controller reminds anyone of that, and a
/// rule the code visibly breaks stops being read.
///
/// So this reads the compiled API for every place a DTO is constructed outside a profile. It reads
/// IL rather than source, so that a moved file cannot make it pass by finding nothing, and so that
/// <c>new()</c> with the type left out is seen too. Lambdas and async methods compile into nested
/// types; each is counted against the class it was written in.
///
/// Not every DTO is a conversion. A result assembled from several queries has no single source
/// to map from, and a request built to call a service with is not converted from anything. Those
/// are named in <see cref="BuiltNotConverted"/>, by class and DTO, under the reason that covers
/// them. A new entry is a decision that a profile does not fit, and an entry nothing matches any
/// more fails too, so the list cannot outlive what it excuses.
///
/// What it cannot see: a conversion to a type that is not a DTO, such as the snapshots a plugin
/// is handed.
/// </remarks>
public class HandWrittenConversionTests
{
    private const string Assembled =
        "A result assembled from several queries or computed values. There is no one source "
        + "object whose shape it takes.";

    private const string Request =
        "A request built to call a service with, on a plugin's behalf. A patch is folded onto "
        + "the card's current values, so there are two sources and neither is the shape.";

    private const string Empty =
        "The empty form, used when the caller sent none or there is nothing to return.";

    private const string FilterTree =
        "The search filter is a tree of DTOs. The parser builds it from text and the resolver "
        + "rebuilds it in canonical form, node by node.";

    private const string ExportDocument =
        "Part of an export file's own structure, written or read member by member as the "
        + "document is walked.";

    private const string Suggestion =
        "A suggestion is a value and a hint, chosen per field from whatever that field holds "
        + "(a project's key, a person's name, a card's ref), some of them after a lookup.";

    private const string Reading =
        "A reading taken from the health checks or the metrics store, not a stored thing's shape.";

    private const string Resolved =
        "Worked out, not copied: the address comes from a provider's settings and the refusal "
        + "from whether one was found.";

    /// <summary>
    /// "Class: Dto" to the reason that class may build that DTO by hand.
    /// </summary>
    private static readonly Dictionary<string, string> BuiltNotConverted = new()
    {
        ["CardService: EpicsResultDto"] = Assembled,
        ["CardService: OutsideLevelDto"] = Assembled,
        ["CardService: QueryCardsResultDto"] = Assembled,
        ["CardSearchService: CardSearchResultDto"] = Assembled,
        ["ContainerPlanning: PlanPreviewDto"] = Assembled,
        ["DependencyChecks: DependencyProblemDto"] = Assembled,
        ["DependencyGraphService: DependencyGraphDto"] = Assembled,
        ["DependencyGraphService: DependencyProblemCountDto"] = Assembled,
        ["DependencyGraphService: DependencyScopeDto"] = Assembled,
        ["PartnerAppsController: PartnerAppsAdminDto"] = Assembled,
        ["PluginAssetsController: PluginTranslationsDto"] = Assembled,
        ["PluginInstallController: AvailablePluginsDto"] = Assembled,
        ["PluginSettingsController: PluginSettingsDto"] = Assembled,
        ["PluginStateCatalog: ExportPluginDto"] = Assembled,
        ["ProgramService: ProgramReportDto"] = Assembled,
        ["ProgramService: ProgramReportRowDto"] = Assembled,
        ["ProgramService: ProgramTimelineDto"] = Assembled,
        ["ProjectService: ProjectKeyCheckDto"] = Assembled,
        ["TaskExportService: TaskExportCountDto"] = Assembled,
        ["TaskImportService: ImportContainerPlanDto"] = Assembled,
        ["TaskImportService: ImportMatchDto"] = Assembled,
        ["TaskImportService: ImportNoticeDto"] = Assembled,
        ["TaskImportService: ImportPluginPlanDto"] = Assembled,
        ["TaskImportService: ImportPreviewDto"] = Assembled,
        ["TaskImportService: ImportResultDto"] = Assembled,
        ["TaskImportService: ImportSprintPlanDto"] = Assembled,

        ["CommentData: CreateCommentDto"] = Request,
        ["WorkItemData: CreateCardDto"] = Request,
        ["WorkItemData: UpdateCardDto"] = Request,

        ["CardsController: QueryCardsResultDto"] = Empty,
        ["TaskTransferController: ImportDecisionsDto"] = Empty,

        ["SearchFilterResolver: SearchAlternativeDto"] = FilterTree,
        ["SearchFilterResolver: SearchFilterDto"] = FilterTree,
        ["SearchFilterResolver: SearchNodeDto"] = FilterTree,
        ["SearchFilterResolver: SearchSortDto"] = FilterTree,
        ["SearchQueryParser: SearchAlternativeDto"] = FilterTree,
        ["SearchQueryParser: SearchFilterDto"] = FilterTree,
        ["SearchQueryParser: SearchNodeDto"] = FilterTree,
        ["SearchQueryParser: SearchSortDto"] = FilterTree,

        ["TaskExportService: ExportDefinitionsDto"] = ExportDocument,
        ["TaskExportService: ExportLinkDto"] = ExportDocument,
        ["TaskExportService: ExportOriginDto"] = ExportDocument,
        ["TaskExportService: ExportWorkflowStateDto"] = ExportDocument,
        ["TaskImportService: ExportDefinitionsDto"] = ExportDocument,
        ["TaskImportService: ExportChecklistItemDto"] = ExportDocument,

        ["SearchValueSuggester: SearchValueDto"] = Suggestion,

        ["SystemHealthReader: HealthCheckDto"] = Reading,
        ["SystemHealthReader: HealthMetricsDto"] = Reading,
        ["SystemHealthReader: ScrapeTargetDto"] = Reading,
        ["SystemHealthReader: SystemHealthDto"] = Reading,
        ["SystemHealthReader: TelemetryStatusDto"] = Reading,

        ["PartnerAppsStore: PartnerAppDto"] = Resolved,
    };

    [Fact]
    public void A_DTO_is_built_by_hand_only_where_this_list_says_why()
    {
        var unexplained = Constructions().Except(BuiltNotConverted.Keys).Order().ToList();

        Assert.True(
            unexplained.Count == 0,
            "Built by hand, outside a profile. Map it (Specs/CodeStandards.md section 2), or add "
                + "it to BuiltNotConverted with the reason a profile does not fit:\n"
                + string.Join("\n", unexplained));
    }

    [Fact]
    public void Every_entry_in_the_list_still_excuses_something()
    {
        var stale = BuiltNotConverted.Keys.Except(Constructions()).Order().ToList();

        Assert.True(stale.Count == 0, "Listed, but no longer built by hand:\n" + string.Join("\n", stale));
    }

    /// <summary>
    /// The scan sees what it is meant to: a class that is known to build a DTO is found doing so.
    /// Without this, a scanner that read nothing would pass both tests above with an empty list.
    /// </summary>
    [Fact]
    public void The_scan_finds_a_construction_inside_an_async_method_and_a_lambda()
    {
        var found = Constructions();

        // Built in an async method, so the construction is in a compiler-generated state machine.
        Assert.Contains("CardSearchService: CardSearchResultDto", found);
        // Built inside a lambda, so it is in a compiler-generated closure class.
        Assert.Contains("SearchValueSuggester: SearchValueDto", found);
    }

    private static HashSet<string> Constructions()
    {
        var found = new HashSet<string>();
        foreach (var type in typeof(ApiProgram).Assembly.GetTypes())
        {
            var written = WrittenIn(type);
            if (typeof(Profile).IsAssignableFrom(written))
            {
                continue;
            }
            const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance
                | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var methods = type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all));
            foreach (var constructed in methods.SelectMany(Constructed))
            {
                if (constructed.Name.EndsWith("Dto", StringComparison.Ordinal))
                {
                    found.Add($"{written.Name}: {constructed.Name}");
                }
            }
        }
        return found;
    }

    /// <summary>
    /// The class a type's code was written in: itself, or the class a compiler-generated closure
    /// or state machine is nested in.
    /// </summary>
    private static Type WrittenIn(Type type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }
        return type;
    }

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    /// <summary>
    /// Every type a method constructs with <c>new</c>.
    /// </summary>
    private static IEnumerable<Type> Constructed(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }
        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring
            ? declaring.GetGenericArguments()
            : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

        var at = 0;
        while (at < il.Length)
        {
            // Two-byte opcodes start with 0xFE.
            var value = il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at];
            var code = OpCodesByValue[value];
            at += code.Size;

            if (code == OpCodes.Newobj)
            {
                Type? constructed = null;
                try
                {
                    var token = BitConverter.ToInt32(il, at);
                    constructed = method.Module.ResolveMethod(token, typeArguments, methodArguments)?.DeclaringType;
                }
                catch (ArgumentException)
                {
                    // A constructor of a type that cannot be loaded here is not one of the API's DTOs.
                }
                if (constructed is not null)
                {
                    yield return constructed;
                }
            }

            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
                _ => 4,
            };
        }
    }
}
