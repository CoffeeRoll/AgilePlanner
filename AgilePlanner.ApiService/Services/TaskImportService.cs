using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Puts a portable document back into a project (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// The governing rule is that <b>nothing is created implicitly</b>. An import that invents states,
/// sprints or users to make itself fit is one that quietly reshapes the project it lands in, so
/// every reference that does not resolve degrades to something safe and is reported. The only
/// things this creates without being asked are the work items themselves.
///
/// Preview and import run the same planner, which is what makes the preview trustworthy: it is not
/// a description of what the import intends to do, it is the import's own plan, stopped one step
/// short of writing.
/// </remarks>
public class TaskImportService(
    ICardRepository _cards,
    IProjectRepository _projects,
    ISprintRepository _sprints,
    CardChanges _changes,
    PlannerTransaction _transaction,
    ICommentRepository _comments,
    IChecklistRepository _checklists,
    ICardLinkRepository _cardLinks,
    ILinkTypeRepository _linkTypes,
    IWorkflowStateRepository _workflowStates,
    IMembershipRepository _members,
    IUserRepository _users,
    IResourceRepository _resources,
    ICardTypeCatalog _cardTypes,
    PluginStateCatalog _pluginState,
    IMapper _mapper,
    ILogger<TaskImportService> _logger) : ITaskImportService
{
    /// <summary>
    /// The document shape this understands. A file from a newer version is refused rather
    /// than half-read: quietly ignoring fields we do not know about loses data without saying so.
    /// </summary>
    private const int SupportedSchema = 1;

    private const string ActionJoin = "join";
    private const string ActionCreate = "create";
    private const string ActionUnassigned = "unassigned";
    private const string ActionImport = "import";
    private const string ActionDrop = "drop";
    private const string ActionKeep = "keep";
    private const string ActionReplace = "replace";

    /// <summary>
    /// The relation an imported resource reference joins the graph with, matching what
    /// attaching one by hand records.
    /// </summary>
    private const string ReferencesRelation = "references";

    public async Task<ImportPreviewDto> PreviewAsync(
        long projectId, TaskExportDocument document, ImportDecisionsDto decisions)
    {
        var plan = await BuildPlanAsync(projectId, document, decisions);
        var preview = new ImportPreviewDto
        {
            ExportedFrom = document.ExportedFrom,
            ExportedAt = document.ExportedAt == default ? null : document.ExportedAt,
            Mode = document.Mode,
            FromThisProject = plan.FromThisProject,
            ItemCount = document.Items.Count,
            CommentCount = document.Items.Sum(i => i.Comments.Count),
            LinkCount = document.Items.Sum(i => i.Links.Count),
            ItemLimit = TaskTransferLimits.MaxItems,
            Blockers = plan.Blockers.Select(b => b.Detail).ToList(),
            BlockersCoded = _mapper.Map<List<MessageDto>>(plan.Blockers),
        };
        if (plan.Blockers.Count > 0)
        {
            return preview;
        }

        preview.CreateCount = plan.Items.Count(i => i.Action == ImportAction.Create);
        preview.ReplaceCount = plan.Items.Count(i => i.Action == ImportAction.Replace);
        preview.JoinCount = plan.Items.Count(i => i.Action == ImportAction.JoinContainer);
        preview.FirstNewRef = plan.FirstNumber is int first ? $"{plan.Project!.Key}-{first}" : null;
        preview.LastNewRef = plan.LastNumber is int last ? $"{plan.Project!.Key}-{last}" : null;
        preview.Sprints = plan.Sprints;
        preview.Containers = plan.Containers;
        preview.SameItems = plan.SameItems;
        preview.TitleMatches = plan.TitleMatches;
        preview.Plugins = plan.Plugins;
        preview.Attention = plan.Notices.ToList(_mapper);
        return preview;
    }

    /// <summary>
    /// Imports a file as one transaction. An import saves many times over (the cards, then what
    /// refers to them, then comments, links and resources), and a file that fails part-way
    /// leaves nothing behind to clean up or to collide with on the second attempt.
    /// </summary>
    public Task<ImportResultDto> ImportAsync(
        long projectId, TaskExportDocument document, ImportDecisionsDto decisions, string importedBy) =>
        _transaction.RunAsync(() => ImportFileAsync(projectId, document, decisions, importedBy));

    private async Task<ImportResultDto> ImportFileAsync(
        long projectId, TaskExportDocument document, ImportDecisionsDto decisions, string importedBy)
    {
        var plan = await BuildPlanAsync(projectId, document, decisions);
        if (plan.Blockers.Count > 0)
        {
            throw new ApiErrorException(plan.Blockers[0]);
        }

        var project = plan.Project!;
        var sprintIdByName = await CreateChosenSprintsAsync(project.Id, document, plan, importedBy);

        // Phase 1: the cards themselves, with every INTERNAL reference left null. A parent or epic
        // ref points at a card in the same file, which does not exist until this save assigns ids.
        var created = new List<Card>();
        // Imported cards go last in the project's order, in the order of the file.
        var rank = (await _cards.GetLastInOrderAsync(project.Id))?.SortOrder;
        foreach (var item in plan.Items.Where(i => i.Action == ImportAction.Create))
        {
            rank = CardRank.After(rank);
            item.Card = NewCard(project.Id, item, sprintIdByName, importedBy, rank.Value);
            created.Add(item.Card);
        }
        await _cards.AddNumberedAsync(project.Id, created);
        if (created.Count > 0)
        {
            // The plan numbered these before anything was saved, for the preview. If somebody
            // created a card in the meantime they were numbered again as they were saved, so the
            // result reports what they got.
            plan.FirstNumber = created[0].Number;
            plan.LastNumber = created[^1].Number;
        }

        // Phase 2: everything that needed those ids - internal references, and the fields of the
        // items being replaced rather than created.
        var cardIdByRef = ResolveRefs(plan);
        var existingById = (await _cards.GetByIdsAsync(
            plan.Items.Where(i => i.Action == ImportAction.Replace && i.TargetCardId is long)
                      .Select(i => i.TargetCardId!.Value).Distinct().ToList()))
            .ToDictionary(c => c.Id);

        var touched = new List<Card>();
        foreach (var item in plan.Items)
        {
            var card = item.Action switch
            {
                ImportAction.Create => item.Card,
                ImportAction.Replace => existingById.GetValueOrDefault(item.TargetCardId ?? 0),
                _ => null, // a joined container is left exactly as it is - joining is not editing
            };
            if (card is null)
            {
                continue;
            }
            if (item.Action == ImportAction.Replace)
            {
                item.PreviousSprintId = card.SprintId;
                ApplyReplace(card, item, sprintIdByName);
                item.Card = card;
            }
            ApplyInternalReferences(card, item, plan, cardIdByRef);
            touched.Add(card);
        }
        await _cards.SaveChangesAsync();

        await AddCommentsAsync(plan, importedBy);
        await AddChecklistsAsync(plan);
        await AddLinksAsync(plan, cardIdByRef);
        await AddResourcesAsync(plan, project.Key, importedBy);
        await RecordSprintScopeAsync(plan);

        _logger.LogInformation(
            "Imported {Created} created, {Replaced} replaced and {Joined} joined items into project {ProjectId}",
            created.Count, plan.Items.Count(i => i.Action == ImportAction.Replace),
            plan.Items.Count(i => i.Action == ImportAction.JoinContainer), project.Id);

        return new ImportResultDto
        {
            Created = created.Count,
            Replaced = plan.Items.Count(i => i.Action == ImportAction.Replace),
            Joined = plan.Items.Count(i => i.Action == ImportAction.JoinContainer),
            FirstRef = plan.FirstNumber is int first ? $"{project.Key}-{first}" : null,
            LastRef = plan.LastNumber is int last ? $"{project.Key}-{last}" : null,
            CardIds = touched.Select(c => c.Id).ToList(),
            Notices = plan.Notices.ToList(_mapper),
        };
    }

    // ---- planning ----

    /// <summary>
    /// Resolves the whole file against the target project without writing anything.
    /// </summary>
    /// <remarks>
    /// Everything the import needs to decide is decided here, in one pass over a snapshot of the
    /// target, so the preview and the import cannot disagree about what will happen.
    /// </remarks>
    private async Task<ImportPlan> BuildPlanAsync(
        long projectId, TaskExportDocument document, ImportDecisionsDto decisions)
    {
        var plan = new ImportPlan();
        var project = await _projects.GetByIdAsync(projectId);
        if (project is null)
        {
            plan.Blockers.Add(TransferErrors.ProjectGone());
            return plan;
        }
        plan.Project = project;

        Normalize(document);
        Validate(document, plan);
        if (plan.Blockers.Count > 0)
        {
            return plan;
        }

        var target = await SnapshotAsync(project);
        plan.LinkTypes = target.LinkTypes;
        plan.ForwardLabels = target.LinkTypes.Select(t => t.ForwardLabel).ToHashSet(StringComparer.OrdinalIgnoreCase);
        plan.FromThisProject = !string.IsNullOrWhiteSpace(document.ExportedFrom?.ProjectKey)
            && string.Equals(document.ExportedFrom!.ProjectKey, project.Key, StringComparison.OrdinalIgnoreCase);

        var categories = document.Definitions.WorkflowStates
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Category, StringComparer.OrdinalIgnoreCase);
        var refsInFile = document.Items.Select(i => i.Ref)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var source in document.Items)
        {
            plan.Items.Add(await PlanItemAsync(source, document, plan, target, categories, decisions));
        }
        FoldSubtasksIntoChecklists(plan);
        refsInFile = plan.Items.Select(i => i.Ref)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nextNumber = await _cards.GetMaxNumberAsync(project.Id) + 1;
        foreach (var item in plan.Items.Where(i => i.Action == ImportAction.Create))
        {
            item.Number = nextNumber++;
            plan.FirstNumber ??= item.Number;
            plan.LastNumber = item.Number;
        }

        plan.Sprints = PlanSprints(plan, target, document, decisions);
        plan.Containers = PlanContainers(plan);
        plan.Plugins = PlanPlugins(project.Id, document, plan, decisions);
        CountDroppedReferences(plan, refsInFile);
        return plan;
    }

    /// <summary>
    /// Fills in the collections a hand-edited file can simply leave out.
    /// </summary>
    /// <remarks>
    /// Export, edit, re-import is a supported round trip, and a person editing JSON deletes the
    /// lines that do not apply. JSON gives us null for those, and every reader below would rather
    /// see an empty list than guard for it - a missing "comments" means no comments, not a bug.
    /// </remarks>
    private static void Normalize(TaskExportDocument document)
    {
        document.Items ??= [];
        document.Plugins ??= [];
        document.Definitions ??= new ExportDefinitionsDto();
        document.Definitions.CardTypes ??= [];
        document.Definitions.WorkflowStates ??= [];
        document.Definitions.Sprints ??= [];
        document.Definitions.LinkTypes ??= [];

        foreach (var item in document.Items)
        {
            item.Tags ??= [];
            item.Comments ??= [];
            item.Checklist ??= [];
            item.Links ??= [];
            item.Resources ??= [];
            item.PluginState ??= new Dictionary<string, Dictionary<string, string?>>();
        }
    }

    /// <summary>
    /// What makes a file unimportable at all, as opposed to imperfectly resolvable.
    /// </summary>
    private static void Validate(TaskExportDocument document, ImportPlan plan)
    {
        if (document.Schema > SupportedSchema)
        {
            plan.Blockers.Add(ImportErrors.NewerFormat(document.Schema));
        }
        if (document.Items.Count == 0)
        {
            plan.Blockers.Add(ImportErrors.NoItems());
        }
        if (document.Items.Count > TaskTransferLimits.MaxItems)
        {
            plan.Blockers.Add(ImportErrors.TooManyItems(document.Items.Count, TaskTransferLimits.MaxItems));
        }

        var untitled = document.Items.Count(i => string.IsNullOrWhiteSpace(i.Title));
        if (untitled > 0)
        {
            // A task with no title is not a task, and creating one would produce a row nobody can
            // find again.
            plan.Blockers.Add(ImportErrors.Untitled(untitled));
        }

        // Refs are how parents and links point at each other. Two items sharing one would silently
        // reattach half the file to the wrong item, which is worse than refusing it.
        var duplicate = document.Items
            .Select(i => i.Ref)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .GroupBy(r => r, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            plan.Blockers.Add(ImportErrors.DuplicateRef(duplicate.Key!));
        }
    }

    /// <summary>
    /// Everything about the target the planner resolves against, read once.
    /// </summary>
    private async Task<ImportTarget> SnapshotAsync(Project project)
    {
        var target = new ImportTarget();

        foreach (var definition in await _cardTypes.GetForProjectAsync(project.Id))
        {
            target.TypesByName[definition.Name] = await _cardTypes.ResolveAsync(definition.Type);
        }
        // What an imported item becomes when it names a type this project does not have.
        //
        // Not a configured per-project default (Specs/QuickAdd.md D5): one value per project can
        // never be right for a file, and being wrong here is invisible because nobody reviews each
        // imported row.
        //
        // It is derived from capabilities rather than named, so a project that has
        // replaced the built-ins with its own types still resolves: ordinary work at the lowest
        // level, which is a Task in a default project. OrderBy is stable, so a tie between
        // same-level types keeps the catalog's own order.
        target.DefaultType = target.TypesByName.Values
            .Where(t => t.Schedulable)
            .OrderBy(t => t.Level ?? int.MaxValue)
            .FirstOrDefault()
            ?? target.TypesByName.Values.FirstOrDefault()
            ?? BuiltInCardTypes.For(CardType.Task);

        var cards = await _cards.GetByProjectAsync(project.Id);
        foreach (var card in cards)
        {
            var reference = $"{project.Key}-{card.Number}";
            target.CardIdByRef.TryAdd(reference, card.Id);
            target.RefById[card.Id] = reference;
            target.CardIdByTitle.TryAdd(card.Title, card.Id);
            target.Cards[card.Id] = card;

            var info = await _cardTypes.ResolveAsync(card.CardTypeId);
            if (info.Kind == CardTypeKind.Container)
            {
                target.ContainerIdByTitle.TryAdd(card.Title, card.Id);
            }
        }

        foreach (var sprint in await _sprints.GetByProjectAsync(project.Id))
        {
            target.SprintIdByName.TryAdd(sprint.Name, sprint.Id);
        }
        target.SprintPoints = await _cards.GetSprintRollupsAsync(project.Id);

        foreach (var member in await _members.GetByProjectAsync(project.Id))
        {
            target.MemberIds.Add(member.UserId);
        }
        foreach (var user in await _users.GetByIdsAsync(target.MemberIds.ToList()))
        {
            target.UserIdByEmail.TryAdd(user.Email, user.Id);
        }

        target.LinkTypes = await _linkTypes.GetAllAsync();
        return target;
    }

    /// <summary>
    /// The workflow of one card type in the target, without seeding it.
    /// </summary>
    /// <remarks>
    /// Read straight from the repository rather than through <c>WorkflowService</c>, which CREATES
    /// a workflow on first read. A preview that wrote rows into the target project would break the
    /// one promise this screen makes. A project whose workflow has not been configured still has
    /// the two fixed states every workflow is bracketed by, so that is the honest fallback.
    /// </remarks>
    private async Task<List<(string Name, string Category)>> StatesForAsync(
        ImportTarget target, long projectId, long cardTypeId)
    {
        if (target.StatesByType.TryGetValue(cardTypeId, out var cached))
        {
            return cached;
        }

        var configured = await _workflowStates.GetForWorkflowAsync(projectId, cardTypeId);
        var states = configured.Count == 0
            ? [(WorkflowState.NewName, WorkflowCategory.New), (WorkflowState.ClosedName, WorkflowCategory.Done)]
            : configured
                .OrderBy(s => s.Position)
                .Select(s => (s.Name, WorkflowCategory.Of(s.Name)))
                .ToList();

        target.StatesByType[cardTypeId] = states;
        return states;
    }

    private async Task<PlannedItem> PlanItemAsync(
        TaskExportItemDto source,
        TaskExportDocument document,
        ImportPlan plan,
        ImportTarget target,
        IReadOnlyDictionary<string, string?> categories,
        ImportDecisionsDto decisions)
    {
        var item = new PlannedItem { Source = source, Ref = source.Ref ?? string.Empty };

        var type = ImportResolver.CardType(source.Type, target.TypeNames, target.DefaultType.Name);
        if (type.Outcome != ImportResolver.Resolution.Matched)
        {
            plan.Notices.Add("type", type.Note);
        }
        item.Type = target.TypesByName.TryGetValue(type.Value!, out var info) ? info : target.DefaultType;

        var states = await StatesForAsync(target, plan.Project!.Id, item.Type.Id);
        var state = ImportResolver.State(
            source.State,
            categories.GetValueOrDefault(source.State ?? string.Empty) ?? WorkflowCategory.Of(source.State),
            states.ToDictionary(s => s.Name, s => s.Name, StringComparer.OrdinalIgnoreCase),
            states);
        item.State = state.Value ?? WorkflowState.NewName;
        if (!string.IsNullOrWhiteSpace(source.State) && state.Outcome != ImportResolver.Resolution.Matched)
        {
            plan.Notices.Add("state", state.Note);
        }

        // Containers and markers never belong to a sprint, exactly as they never do when a card is
        // created by hand.
        if (item.Type.Schedulable && !string.IsNullOrWhiteSpace(source.Sprint))
        {
            var sprint = ImportResolver.Sprint(source.Sprint, target.SprintNames);
            if (sprint.Outcome == ImportResolver.Resolution.Matched)
            {
                item.SprintName = sprint.Value;
            }
            else if (decisions.CreateSprints.Contains(source.Sprint!, StringComparer.OrdinalIgnoreCase))
            {
                item.SprintName = source.Sprint; // created below, because somebody asked for it
            }
            else
            {
                plan.Notices.Add("sprint", sprint.Note);
            }
        }

        var assignee = ImportResolver.Assignee(source.Assignee, target.MemberEmails);
        if (assignee.Outcome == ImportResolver.Resolution.Matched)
        {
            item.AssignedUserId = target.UserIdByEmail[assignee.Value!];
        }
        else if (!string.IsNullOrWhiteSpace(source.Assignee))
        {
            plan.Notices.Add("assignee", assignee.Note);
        }

        PlanPluginState(item, plan, decisions);
        PlanAction(item, document, plan, target, decisions);
        return item;
    }

    /// <summary>
    /// Which sections of an item's plugin state survive.
    /// </summary>
    /// <remarks>
    /// An import is a client-supplied payload, so data for a plugin that IS here is filtered against
    /// the fields that plugin declared - the same rule the card editor's writes obey. Data for a
    /// plugin that is not here is dropped unless somebody chose to keep it, and what is kept is a
    /// flat map of strings because that is all the document format can express: keeping it stores no
    /// shape a plugin could not have stored itself.
    /// </remarks>
    private void PlanPluginState(PlannedItem item, ImportPlan plan, ImportDecisionsDto decisions)
    {
        foreach (var section in item.Source.PluginState)
        {
            plan.PluginItemCounts[section.Key] = plan.PluginItemCounts.GetValueOrDefault(section.Key) + 1;

            var contributor = _pluginState.Find(section.Key, plan.Project!.Id);
            if (contributor is not null)
            {
                item.PluginState[contributor.Key] = _pluginState.AcceptDeclared(contributor, section.Value);
            }
            else if (decisions.KeepPluginData.Contains(section.Key, StringComparer.OrdinalIgnoreCase))
            {
                item.PluginState[section.Key] = section.Value.ToDictionary(
                    field => field.Key,
                    field => (object?)(string.IsNullOrWhiteSpace(field.Value) ? null : field.Value!.Trim()));
            }
        }
    }

    /// <summary>
    /// Whether this item creates something, replaces something, or joins something.
    /// </summary>
    private static void PlanAction(
        PlannedItem item,
        TaskExportDocument document,
        ImportPlan plan,
        ImportTarget target,
        ImportDecisionsDto decisions)
    {
        // An explicit choice wins over everything below it: the person saw the pair and agreed to it.
        if (!string.IsNullOrWhiteSpace(item.Ref)
            && decisions.Replace.TryGetValue(item.Ref, out var chosen)
            && target.Cards.ContainsKey(chosen))
        {
            item.Action = ImportAction.Replace;
            item.TargetCardId = chosen;
        }
        else if (item.Type.Kind == CardTypeKind.Container
                 && ImportResolver.MatchContainer(item.Source.Title, target.ContainerIdByTitle) is long container)
        {
            // A second "Checkout rewrite" is a mistake, not a coincidence.
            item.Action = ImportAction.JoinContainer;
            item.TargetCardId = container;
        }

        var collision = ImportResolver.Classify(
            item.Source, document.ExportedFrom?.ProjectKey, plan.Project!.Key,
            existingRefs: target.Refs, existingTitles: target.Titles);

        if (collision == ImportResolver.Collision.SameItem
            && target.CardIdByRef.TryGetValue(item.Ref, out var sameId))
        {
            plan.SameItems.Add(Match(item, sameId, target));
        }
        else if (collision == ImportResolver.Collision.SameTitle
                 && item.Action == ImportAction.Create
                 && target.CardIdByTitle.TryGetValue(item.Source.Title, out var sameTitleId))
        {
            plan.TitleMatches.Add(Match(item, sameTitleId, target));
        }

        static ImportMatchDto Match(PlannedItem item, long existingId, ImportTarget target) => new()
        {
            Ref = item.Ref,
            Title = item.Source.Title,
            ExistingCardId = existingId,
            ExistingRef = target.RefById.GetValueOrDefault(existingId, string.Empty),
            Action = item.Action switch
            {
                ImportAction.Replace => ActionReplace,
                ImportAction.JoinContainer => ActionJoin,
                _ => ActionCreate,
            },
        };
    }

    /// <summary>
    /// Every sprint the file names, and what happens to it here.
    /// </summary>
    /// <remarks>
    /// Joining an existing sprint changes what that sprint IS - 20 points committed becoming 34 is a
    /// different sprint - so the arithmetic is stated rather than left to be discovered afterwards.
    /// </remarks>
    private static List<ImportSprintPlanDto> PlanSprints(
        ImportPlan plan, ImportTarget target, TaskExportDocument document, ImportDecisionsDto decisions)
    {
        var named = document.Items
            .Where(i => !string.IsNullOrWhiteSpace(i.Sprint))
            .GroupBy(i => i.Sprint!, StringComparer.OrdinalIgnoreCase);

        var plans = new List<ImportSprintPlanDto>();
        foreach (var group in named)
        {
            var landing = plan.Items
                .Where(i => string.Equals(i.SprintName, group.Key, StringComparison.OrdinalIgnoreCase)
                            && i.Action != ImportAction.JoinContainer)
                .ToList();
            var existsHere = target.SprintIdByName.TryGetValue(group.Key, out var sprintId);

            plans.Add(new ImportSprintPlanDto
            {
                Name = group.Key,
                ExistsHere = existsHere,
                Action = existsHere
                    ? ActionJoin
                    : decisions.CreateSprints.Contains(group.Key, StringComparer.OrdinalIgnoreCase)
                        ? ActionCreate
                        : ActionUnassigned,
                AddedPoints = landing.Sum(i => i.Source.StoryPoints ?? 0),
                CurrentPoints = existsHere && target.SprintPoints.TryGetValue(sprintId, out var counts)
                    ? counts.TotalPoints
                    : existsHere ? 0 : null,
                ItemCount = landing.Count,
            });
        }
        return plans;
    }

    private static List<ImportContainerPlanDto> PlanContainers(ImportPlan plan) =>
        plan.Items
            .Where(i => i.Type.Kind == CardTypeKind.Container)
            .Select(i => new ImportContainerPlanDto
            {
                Ref = i.Ref,
                Title = i.Source.Title,
                ExistsHere = i.Action == ImportAction.JoinContainer,
                ExistingCardId = i.Action == ImportAction.JoinContainer ? i.TargetCardId : null,
                Action = i.Action == ImportAction.JoinContainer ? ActionJoin : ActionCreate,
                AddedItemCount = plan.Items.Count(other =>
                    !string.IsNullOrWhiteSpace(other.Source.Epic) &&
                    string.Equals(other.Source.Epic, i.Ref, StringComparison.OrdinalIgnoreCase)),
            })
            .ToList();

    /// <summary>
    /// What happens to each plugin's data, named and versioned.
    /// </summary>
    /// <remarks>
    /// The manifest is what turns "plugin data for jenkins was dropped" into something a person can
    /// act on: it says which plugin, at which version, so they can install it and import again.
    /// </remarks>
    private List<ImportPluginPlanDto> PlanPlugins(
        long projectId, TaskExportDocument document, ImportPlan plan, ImportDecisionsDto decisions)
    {
        var byKey = document.Plugins
            .Where(p => !string.IsNullOrWhiteSpace(p.Key))
            .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var keys = plan.PluginItemCounts.Keys
            .Concat(byKey.Values.Where(p => p.HasData).Select(p => p.Key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);

        var plans = new List<ImportPluginPlanDto>();
        foreach (var key in keys)
        {
            var manifest = byKey.GetValueOrDefault(key);
            var installed = _pluginState.Find(key, projectId) is not null;
            var kept = decisions.KeepPluginData.Contains(key, StringComparer.OrdinalIgnoreCase);
            var itemCount = plan.PluginItemCounts.GetValueOrDefault(key);

            plans.Add(new ImportPluginPlanDto
            {
                Key = key,
                Name = manifest?.Name ?? key,
                Version = manifest?.Version,
                Installed = installed,
                Action = installed ? ActionImport : kept ? ActionKeep : ActionDrop,
                ItemCount = itemCount,
            });

            if (!installed && !kept && itemCount > 0)
            {
                var version = string.IsNullOrWhiteSpace(manifest?.Version) ? "" : $" {manifest!.Version}";
                plan.Notices.Add("plugin", ImportErrors.PluginDataDropped($"{manifest?.Name ?? key}{version}"), itemCount);
            }
        }
        return plans;
    }

    /// <summary>
    /// Rows that are a work item under another work item become lines of that item's checklist.
    /// </summary>
    /// <remarks>
    /// A file exported before checklists existed carries a task's subtasks as rows of their own,
    /// each naming the task as its parent. A work item no longer holds cards (Specs/CardHierarchy.md),
    /// so such a row is read as what it was used for: a line to tick off. Its title and whether it
    /// was closed carry over; the rest of the row does not, and the preview says how many rows were
    /// folded so that nobody is surprised by the count of cards.
    /// </remarks>
    private static void FoldSubtasksIntoChecklists(ImportPlan plan)
    {
        var folded = plan.Items
            .Where(i => i.Type.Kind == CardTypeKind.WorkItem
                && !string.IsNullOrWhiteSpace(i.Source.Parent)
                && plan.ByRef.TryGetValue(i.Source.Parent!, out var parent)
                && parent != i
                && parent.Type.Kind == CardTypeKind.WorkItem)
            .ToList();
        if (folded.Count == 0)
        {
            return;
        }
        foreach (var row in folded)
        {
            plan.ByRef[row.Source.Parent!].FoldedLines.Add(new ExportChecklistItemDto
            {
                Title = row.Source.Title,
                Done = row.State == WorkflowState.ClosedName,
            });
        }
        plan.Remove(folded);
        plan.Notices.Add("checklist", ImportErrors.SubtasksBecameChecklistItems(folded.Count), folded.Count);
    }

    /// <summary>
    /// References that point outside the file, counted once rather than per item - a
    /// dropped link is a fact about the file, and forty of them are one fact.
    /// </summary>
    private static void CountDroppedReferences(ImportPlan plan, ISet<string> refsInFile)
    {
        var links = plan.Items.Sum(i => i.Source.Links.Count(l => !ImportResolver.LinkSurvives(l, refsInFile)));
        if (links > 0)
        {
            plan.Notices.Add("link", ImportErrors.LinksDropped(links), links);
        }

        var parents = plan.Items.Count(i =>
            !string.IsNullOrWhiteSpace(i.Source.Parent) && !refsInFile.Contains(i.Source.Parent!));
        if (parents > 0)
        {
            plan.Notices.Add("parent", ImportErrors.ParentsDropped(parents), parents);
        }

        var epics = plan.Items.Count(i =>
            !string.IsNullOrWhiteSpace(i.Source.Epic) && !refsInFile.Contains(i.Source.Epic!));
        if (epics > 0)
        {
            plan.Notices.Add("epic", ImportErrors.EpicsDropped(epics), epics);
        }

        // Link labels are resolved here rather than while writing, so the PREVIEW says which
        // relations this deployment does not have. A preview that only reported what the writing
        // pass happened to notice would be a different answer from the import's.
        foreach (var link in plan.Items.SelectMany(i => i.Source.Links)
                     .Where(l => ImportResolver.LinkSurvives(l, refsInFile)))
        {
            var type = ImportResolver.LinkType(link.Type, plan.ForwardLabels, plan.FallbackLinkLabel);
            if (type.Outcome != ImportResolver.Resolution.Matched)
            {
                plan.Notices.Add("linkType", type.Note);
            }
        }
    }

    // ---- writing ----

    private async Task<Dictionary<string, long>> CreateChosenSprintsAsync(
        long projectId, TaskExportDocument document, ImportPlan plan, string importedBy)
    {
        var byName = (await _sprints.GetByProjectAsync(projectId))
            .ToDictionary(s => s.Name, s => s.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var sprint in plan.Sprints.Where(s => s.Action == ActionCreate && !byName.ContainsKey(s.Name)))
        {
            // Only ever because somebody asked: a sprint invents a schedule and a commitment.
            var definition = document.Definitions.Sprints
                .FirstOrDefault(d => string.Equals(d.Name, sprint.Name, StringComparison.OrdinalIgnoreCase));
            var created = await _sprints.AddAsync(new Sprint
            {
                ProjectId = projectId,
                Name = sprint.Name,
                StartDate = Timestamps.ToUtc(definition?.StartDate),
                EndDate = Timestamps.ToUtc(definition?.EndDate),
                Status = SprintStatus.Planned,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                CreatedByName = importedBy,
            });
            byName[created.Name] = created.Id;
            _logger.LogInformation("Import created sprint '{Sprint}' in project {ProjectId}", created.Name, projectId);
        }
        return byName;
    }

    private Card NewCard(
        long projectId, PlannedItem item, IReadOnlyDictionary<string, long> sprintIdByName,
        string importedBy, long sortOrder)
    {
        var now = DateTime.UtcNow;
        var card = new Card
        {
            ProjectId = projectId,
            Number = item.Number,
            Title = item.Source.Title.Trim(),
            Description = item.Source.Body,
            CardTypeId = item.Type.Id,
            State = item.State,
            StoryPoints = item.Source.StoryPoints,
            StartDate = Timestamps.ToUtc(item.Source.StartDate),
            DueDate = Timestamps.ToUtc(item.Source.DueDate),
            Tags = CardTags.Normalize(item.Source.Tags),
            AssignedUserId = item.AssignedUserId,
            SprintId = SprintIdFor(item, sprintIdByName),
            SortOrder = sortOrder,
            CreatedAt = Timestamps.ToUtc(item.Source.CreatedAt) ?? now,
            UpdatedAt = now,
            // The original author, as text. Who created this item HERE is the importer, and that is
            // what the audit trail records - the item should not claim someone else did it.
            CreatedByName = string.IsNullOrWhiteSpace(item.Source.CreatedByName)
                ? importedBy
                : item.Source.CreatedByName!.Trim(),
        };
        CardChanges.ApplyCompletion(card);
        ApplyPluginState(card, item);
        return card;
    }

    /// <summary>
    /// Applies the fields the file CARRIED, and only those.
    /// </summary>
    /// <remarks>
    /// A minimal export carries type, title and description; replacing with one must not blank the
    /// sprint, assignee and points it never mentioned. That is what makes export, edit, re-import a
    /// supported round trip rather than a destructive one - and it means clearing a field is
    /// something you do in the app, never a side effect of importing a file.
    /// </remarks>
    private void ApplyReplace(Card card, PlannedItem item, IReadOnlyDictionary<string, long> sprintIdByName)
    {
        var source = item.Source;
        card.Title = source.Title.Trim();
        card.CardTypeId = item.Type.Id;
        if (source.Body is not null)
        {
            card.Description = source.Body;
        }
        if (!string.IsNullOrWhiteSpace(source.State))
        {
            card.State = item.State;
        }
        if (source.StoryPoints is not null)
        {
            card.StoryPoints = source.StoryPoints;
        }
        if (source.StartDate is not null)
        {
            card.StartDate = Timestamps.ToUtc(source.StartDate);
        }
        if (source.DueDate is not null)
        {
            card.DueDate = Timestamps.ToUtc(source.DueDate);
        }
        if (source.Tags.Count > 0)
        {
            card.Tags = CardTags.Normalize(source.Tags);
        }
        if (item.AssignedUserId is not null)
        {
            card.AssignedUserId = item.AssignedUserId;
        }
        if (item.SprintName is not null)
        {
            card.SprintId = SprintIdFor(item, sprintIdByName);
        }
        card.UpdatedAt = DateTime.UtcNow;
        CardChanges.ApplyCompletion(card);
        ApplyPluginState(card, item);
    }

    /// <summary>
    /// Parent and epic, once every card in the file has an id.
    /// </summary>
    private static void ApplyInternalReferences(
        Card card, PlannedItem item, ImportPlan plan, IReadOnlyDictionary<string, long> cardIdByRef)
    {
        if (!string.IsNullOrWhiteSpace(item.Source.Epic)
            && cardIdByRef.TryGetValue(item.Source.Epic!, out var epicId)
            && plan.ByRef.TryGetValue(item.Source.Epic!, out var epic)
            && epic.Type.Kind == CardTypeKind.Container
            && item.Type.Kind != CardTypeKind.Container)
        {
            card.EpicId = epicId;
        }
        if (!string.IsNullOrWhiteSpace(item.Source.Parent)
            && cardIdByRef.TryGetValue(item.Source.Parent!, out var parentId)
            && plan.ByRef.TryGetValue(item.Source.Parent!, out var parent)
            && parentId != card.Id
            && CardHierarchy.CanParent(item.Type, parent.Type))
        {
            card.ParentId = parentId;
        }
    }

    /// <summary>
    /// Every ref in the file mapped to the card it now means here - created, replaced, or
    /// the existing container it joined.
    /// </summary>
    private static Dictionary<string, long> ResolveRefs(ImportPlan plan)
    {
        var byRef = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan.Items.Where(i => !string.IsNullOrWhiteSpace(i.Ref)))
        {
            var id = item.Action == ImportAction.Create ? item.Card?.Id : item.TargetCardId;
            if (id is long cardId && cardId != 0)
            {
                byRef[item.Ref] = cardId;
            }
        }
        return byRef;
    }

    private async Task AddCommentsAsync(ImportPlan plan, string importedBy)
    {
        // Appended, never replaced: a comment is a record of somebody saying something, and an
        // import should not be able to delete it.
        var comments = new List<CardComment>();
        foreach (var item in plan.Items.Where(i => i.Card is not null))
        {
            foreach (var comment in item.Source.Comments.Where(c => !string.IsNullOrWhiteSpace(c.Body)))
            {
                var written = Timestamps.ToUtc(comment.CreatedAt) ?? DateTime.UtcNow;
                comments.Add(new CardComment
                {
                    CardId = item.Card!.Id,
                    Body = comment.Body,
                    CreatedAt = written,
                    UpdatedAt = written,
                    CreatedByName = string.IsNullOrWhiteSpace(comment.Author) ? importedBy : comment.Author!.Trim(),
                });
            }
        }
        await _comments.AddRangeAsync(comments);
    }

    /// <summary>
    /// Each card's checklist from the file. A replaced card's list is replaced only when the file
    /// gives it one: a row that says nothing about a checklist leaves the card's alone.
    /// </summary>
    private async Task AddChecklistsAsync(ImportPlan plan)
    {
        var withLists = plan.Items
            .Where(i => i.Card is not null && i.Lines.Any(l => !string.IsNullOrWhiteSpace(l.Title)))
            .ToList();
        await _checklists.RemoveForCardsAsync(withLists
            .Where(i => i.Action == ImportAction.Replace)
            .Select(i => i.Card!.Id)
            .ToList());

        var items = new List<CardChecklistItem>();
        foreach (var item in withLists)
        {
            var position = 0;
            foreach (var line in item.Lines.Where(l => !string.IsNullOrWhiteSpace(l.Title)))
            {
                var title = line.Title.Trim();
                items.Add(new CardChecklistItem
                {
                    CardId = item.Card!.Id,
                    Title = title.Length > CardChecklistItem.TitleMaxLength ? title[..CardChecklistItem.TitleMaxLength] : title,
                    IsDone = line.Done,
                    CompletedAt = line.Done ? DateTime.UtcNow : null,
                    Position = position++,
                });
            }
        }
        await _checklists.AddRangeAsync(items);
    }

    private async Task AddLinksAsync(ImportPlan plan, IReadOnlyDictionary<string, long> cardIdByRef)
    {
        var byForward = plan.LinkTypes.ToDictionary(t => t.ForwardLabel, t => t.Id, StringComparer.OrdinalIgnoreCase);
        if (byForward.Count == 0)
        {
            return; // nothing to label a link with
        }
        var fallbackId = byForward[plan.FallbackLinkLabel];

        // Existing links between the touched cards, so a re-import does not double them.
        var touchedIds = cardIdByRef.Values.Distinct().ToList();
        var existing = (await _cardLinks.GetForCardsAsync(touchedIds))
            .Select(l => Pair(l.SourceCardId, l.TargetCardId))
            .ToHashSet();

        var links = new List<CardLink>();
        foreach (var item in plan.Items.Where(i => i.Card is not null))
        {
            foreach (var link in item.Source.Links)
            {
                if (string.IsNullOrWhiteSpace(link.To) || !cardIdByRef.TryGetValue(link.To, out var targetId))
                {
                    continue; // counted as dropped by the planner
                }
                var sourceId = item.Card!.Id;
                if (sourceId == targetId || !existing.Add(Pair(sourceId, targetId)))
                {
                    continue;
                }
                // The planner already reported any label this deployment does not have.
                var type = ImportResolver.LinkType(link.Type, plan.ForwardLabels, plan.FallbackLinkLabel);
                links.Add(new CardLink
                {
                    SourceCardId = sourceId,
                    TargetCardId = targetId,
                    LinkTypeId = byForward.GetValueOrDefault(type.Value!, fallbackId),
                    CreatedAt = DateTime.UtcNow,
                });
            }
        }
        await _cardLinks.AddRangeAsync(links);

        // A link is one relationship however it is written down, so both orderings are the same pair.
        static (long, long) Pair(long a, long b) => a < b ? (a, b) : (b, a);
    }

    /// <summary>
    /// Re-attaches external references.
    /// </summary>
    /// <remarks>
    /// Written verbatim rather than resolved through the provider registry, which is the point of
    /// keeping them: a Gitea branch exported from one deployment points at THAT Gitea, and asking a
    /// provider to resolve it would drop the most useful links in the file on any server where the
    /// plugin is absent. Kept, and left to resolve or fail on its own.
    /// </remarks>
    private async Task AddResourcesAsync(ImportPlan plan, string projectKey, string importedBy)
    {
        foreach (var item in plan.Items.Where(i => i.Card is not null && i.Source.Resources.Count > 0))
        {
            var card = item.Card!;
            var subject = await EnsureCardRefAsync(card, projectKey, importedBy);
            foreach (var resource in item.Source.Resources.Where(r => !string.IsNullOrWhiteSpace(r.Uri)))
            {
                var reference = await _resources.GetRefByUriAsync(card.ProjectId, resource.Uri)
                    ?? await _resources.AddRefAsync(new ResourceRef
                    {
                        ProjectId = card.ProjectId,
                        Provider = resource.Provider,
                        Kind = resource.Kind,
                        Uri = resource.Uri,
                        Url = resource.Url,
                        Title = resource.Title ?? resource.Uri,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow,
                        CreatedByName = importedBy,
                    });
                if (await _resources.FindLinkAsync(subject.Id, reference.Id, ReferencesRelation) is null)
                {
                    await _resources.AddLinkAsync(new ResourceLink
                    {
                        SourceRefId = subject.Id,
                        TargetRefId = reference.Id,
                        Relation = ReferencesRelation,
                        CreatedAt = DateTime.UtcNow,
                        CreatedByName = importedBy,
                    });
                }
            }
        }
    }

    /// <summary>
    /// The card's own node in the reference graph, created on first use exactly as
    /// attaching a resource by hand creates it.
    /// </summary>
    private async Task<ResourceRef> EnsureCardRefAsync(Card card, string projectKey, string importedBy)
    {
        var uri = $"agileplanner://card/{card.Id}";
        return await _resources.GetRefByUriAsync(card.ProjectId, uri)
            ?? await _resources.AddRefAsync(new ResourceRef
            {
                ProjectId = card.ProjectId,
                Provider = "card",
                Kind = "card",
                Uri = uri,
                Title = $"{projectKey}-{card.Number} - {card.Title}",
                ExternalId = card.Id.ToString(),
                Status = card.State,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                LastSyncedAt = DateTime.UtcNow,
                CreatedByName = importedBy,
            });
    }

    /// <summary>
    /// Records imported work arriving in an ACTIVE sprint as a scope change.
    /// </summary>
    /// <remarks>
    /// The same events adding or moving work by hand records, by the same rule, which
    /// <see cref="CardChanges"/> holds. A sprint's history should not have a gap where an import
    /// happened - fourteen points appearing mid-sprint is exactly what the scope report exists to
    /// show.
    /// </remarks>
    private async Task RecordSprintScopeAsync(ImportPlan plan)
    {
        foreach (var item in plan.Items.Where(i => i.Card is not null))
        {
            // A replace that left the sprint alone changed nobody's scope, and records nothing.
            await _changes.RecordSprintScopeAsync(item.Card!, item.PreviousSprintId, item.Card!.SprintId);
        }
    }

    // ---- small shared rules ----

    private static long? SprintIdFor(PlannedItem item, IReadOnlyDictionary<string, long> sprintIdByName) =>
        item.Type.Schedulable && item.SprintName is not null
            && sprintIdByName.TryGetValue(item.SprintName, out var id)
            ? id
            : null;

    private static void ApplyPluginState(Card card, PlannedItem item)
    {
        foreach (var section in item.PluginState.Where(s => s.Value.Count > 0))
        {
            card.PluginState = PluginStateWriter.Merge(card.PluginState, section.Key, section.Value);
        }
    }

    // ---- the plan ----

    private enum ImportAction
    {
        /// <summary>
        /// A new item. The default, and what every unmatched item does.
        /// </summary>
        Create,

        /// <summary>
        /// Overwrite an existing item's carried fields, because somebody chose to.
        /// </summary>
        Replace,

        /// <summary>
        /// Use the existing container of the same name instead of making a second one.
        /// Creates nothing and changes nothing - only the file's refs point somewhere new.
        /// </summary>
        JoinContainer,
    }

    private sealed class PlannedItem
    {
        public required TaskExportItemDto Source { get; init; }
        public required string Ref { get; init; }
        public CardTypeInfo Type { get; set; } = BuiltInCardTypes.For(CardType.Task);
        public string State { get; set; } = WorkflowState.NewName;
        public string? SprintName { get; set; }
        public Guid? AssignedUserId { get; set; }
        public ImportAction Action { get; set; } = ImportAction.Create;
        public long? TargetCardId { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// The sprint the card was in BEFORE a replace, so a scope change can be told from
        /// a replace that left the sprint alone.
        /// </summary>
        public long? PreviousSprintId { get; set; }

        /// <summary>
        /// Checklist lines that came from the file's subtask rows under this item, kept apart
        /// from <see cref="Source"/> so planning never changes the document it was given.
        /// </summary>
        public List<ExportChecklistItemDto> FoldedLines { get; } = new();

        /// <summary>
        /// The card's checklist as the file gives it: its own lines, then its folded subtasks.
        /// </summary>
        public IEnumerable<ExportChecklistItemDto> Lines => Source.Checklist.Concat(FoldedLines);

        /// <summary>
        /// Accepted sections only, ready to merge into the card's plugin state.
        /// </summary>
        public Dictionary<string, IReadOnlyDictionary<string, object?>> PluginState { get; } = new();

        /// <summary>
        /// The card this became, filled in while writing. Null for a joined container,
        /// which writes nothing.
        /// </summary>
        public Card? Card { get; set; }
    }

    private sealed class ImportPlan
    {
        public Project? Project { get; set; }
        public bool FromThisProject { get; set; }
        public List<ApiError> Blockers { get; } = new();
        public List<PlannedItem> Items { get; } = new();
        public List<ImportSprintPlanDto> Sprints { get; set; } = new();
        public List<ImportContainerPlanDto> Containers { get; set; } = new();
        public List<ImportMatchDto> SameItems { get; } = new();
        public List<ImportMatchDto> TitleMatches { get; } = new();
        public List<ImportPluginPlanDto> Plugins { get; set; } = new();
        public NoticeLog Notices { get; } = new();

        /// <summary>
        /// How many items carry data for each contributor key.
        /// </summary>
        public Dictionary<string, int> PluginItemCounts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int? FirstNumber { get; set; }
        public int? LastNumber { get; set; }

        public IReadOnlyList<LinkType> LinkTypes { get; set; } = [];
        public ISet<string> ForwardLabels { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// What a link whose type is not in this deployment degrades to: a symmetric
        /// relation ("relates to") if there is one, otherwise whatever comes first. Losing the
        /// label is a far smaller loss than losing the relationship.
        /// </summary>
        public string FallbackLinkLabel => (LinkTypes.FirstOrDefault(t =>
            string.Equals(t.ForwardLabel, t.ReverseLabel, StringComparison.OrdinalIgnoreCase))
            ?? LinkTypes.FirstOrDefault())?.ForwardLabel ?? "relates to";

        private Dictionary<string, PlannedItem>? _byRef;

        /// <summary>
        /// Takes items out of the plan, and forgets the lookup built over the old list.
        /// </summary>
        public void Remove(IReadOnlyCollection<PlannedItem> items)
        {
            Items.RemoveAll(items.Contains);
            _byRef = null;
        }

        /// <summary>
        /// The file's items by ref, for resolving one item's reference to another.
        /// </summary>
        public IReadOnlyDictionary<string, PlannedItem> ByRef => _byRef ??= Items
            .Where(i => !string.IsNullOrWhiteSpace(i.Ref))
            .GroupBy(i => i.Ref, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A snapshot of the target project, read once so the planner never queries per item.
    /// </summary>
    private sealed class ImportTarget
    {
        public Dictionary<string, CardTypeInfo> TypesByName { get; } = new(StringComparer.OrdinalIgnoreCase);
        public CardTypeInfo DefaultType { get; set; } = BuiltInCardTypes.For(CardType.Task);
        public Dictionary<long, List<(string Name, string Category)>> StatesByType { get; } = new();
        public Dictionary<long, Card> Cards { get; } = new();
        public Dictionary<string, long> CardIdByRef { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<long, string> RefById { get; } = new();
        public Dictionary<string, long> CardIdByTitle { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> ContainerIdByTitle { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> SprintIdByName { get; } = new(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyDictionary<long, ContainerCounts> SprintPoints { get; set; } =
            new Dictionary<long, ContainerCounts>();
        public HashSet<Guid> MemberIds { get; } = new();
        public Dictionary<string, Guid> UserIdByEmail { get; } = new(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyList<LinkType> LinkTypes { get; set; } = [];

        // The same keys as sets, for the resolver. Built once - the planner asks these questions
        // per item, and rebuilding a hash set for every one of a thousand items is a cost nobody
        // would notice adding and everybody would notice profiling.
        private ISet<string>? _typeNames, _refs, _titles, _sprintNames, _memberEmails;

        public ISet<string> TypeNames => _typeNames ??= Keys(TypesByName);
        public ISet<string> Refs => _refs ??= Keys(CardIdByRef);
        public ISet<string> Titles => _titles ??= Keys(CardIdByTitle);
        public ISet<string> SprintNames => _sprintNames ??= Keys(SprintIdByName);
        public ISet<string> MemberEmails => _memberEmails ??= Keys(UserIdByEmail);

        private static ISet<string> Keys<T>(Dictionary<string, T> source) =>
            source.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The degradations, aggregated by cause.
    /// </summary>
    /// <remarks>
    /// One line per cause, not per item: "3 assignees are not members here" is something a person
    /// reads, and three hundred identical lines is something they scroll past.
    /// </remarks>
    private sealed class NoticeLog
    {
        // Keyed by the English, which the code and its arguments decide, so one cause reported by
        // forty items is one notice with a count of forty.
        private readonly Dictionary<(string Kind, string Detail), (ApiError Note, int Count)> _notices = new();

        public void Add(string kind, ApiError? note, int count = 1)
        {
            if (note is null)
            {
                return;
            }
            var key = (kind, note.Detail);
            _notices[key] = (note, (_notices.TryGetValue(key, out var seen) ? seen.Count : 0) + count);
        }

        public List<ImportNoticeDto> ToList(IMapper mapper) => _notices
            .Select(pair => new ImportNoticeDto
            {
                Kind = pair.Key.Kind,
                Message = pair.Value.Note.Detail,
                MessageCoded = mapper.Map<MessageDto>(pair.Value.Note),
                Count = pair.Value.Count,
            })
            .OrderBy(n => n.Kind, StringComparer.Ordinal)
            .ThenBy(n => n.Message, StringComparer.Ordinal)
            .ToList();
    }
}
