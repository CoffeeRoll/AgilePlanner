import { createApi, fetchBaseQuery, type BaseQueryFn } from "@reduxjs/toolkit/query/react";
import type { FetchArgs, FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { clearSession, forceRefresh, getAccessToken } from "../auth";
import { config } from "../config";
import type {
  AddProjectMemberDto,
  AttachResourceDto,
  BoardColumnDto,
  BoardDto,
  CardCommentDto,
  CardDto,
  CardLinkDto,
  CardType,
  CardTypeDefinitionDto,
  EpicsResultDto,
  ImportDecisionsDto,
  ImportPreviewDto,
  ImportResultDto,
  ProjectKeyCheckDto,
  TaskExportCountDto,
  UpsertCardTypeDto,
  CreateCardLinkDto,
  CreateLinkTypeDto,
  LinkTypeDto,
  RequirementDto,
  TestPlanDto,
  TestPlanStepDto,
  SaveTestPlanStepDto,
  TestStepTemplateDto,
  CreateTestStepTemplateDto,
  UpdateTestStepTemplateDto,
  TestRunDto,
  TestRunStepDto,
  UpdateTestRunDto,
  UpdateTestRunStepDto,
  CreateTestPlanDto,
  UpdateTestPlanDto,
  CreateRequirementDto,
  UpdateRequirementDto,
  AvailablePluginsDto,
  PluginSettingsDto,
  PluginStateDto,
  ResourceContentDto,
  ResourceLinkDto,
  ProjectPluginDto,
  ResourceProviderDto,
  ResourceRefDto,
  ResourceSearchResultDto,
  ResourceSubjectType,
  UpdateProjectDto,
  UpdateSprintDto,
  CreateBoardColumnDto,
  UpdateBoardColumnDto,
  CreateCardDto,
  CreateCommentDto,
  FlagCardDto,
  CreateWorkflowStateDto,
  CreateProjectDto,
  CreateSprintDto,
  CreateSwimlaneDto,
  CardFieldContributorDto,
  ProgramTimelineDto,
  ProgramReportDto,
  QueryCardsResultDto,
  SetUserPermissionsDto,
  SprintScopeEventDto,
  MoveCardDto,
  ProjectDto,
  ReorderCardDto,
  ScheduleCardDto,
  ProjectMemberDto,
  ProjectRole,
  SprintDto,
  SwimlaneDto,
  UpdateCardDto,
  WorkflowStateDto,
  UpdateProfileDto,
  UserDto,
} from "../types";

const rawBaseQuery = fetchBaseQuery({
  // apiUrl="" -> "/api/v1" (same-origin via the container's nginx proxy); full URL in dev.
  baseUrl: `${config.apiUrl}/api/v1`,
  prepareHeaders: async (headers) => {
    const token = await getAccessToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    return headers;
  },
});

// A 401 usually just means the access token lapsed mid-request (or was rejected for clock skew).
// Force one refresh and retry before giving up: only a SECOND 401 - i.e. the refresh itself
// couldn't produce a usable token - drops the session and bounces back to the login form. This
// keeps a single expired request from logging the user out.
const baseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = async (args, apiCtx, extra) => {
  let result = await rawBaseQuery(args, apiCtx, extra);
  if (result.error && result.error.status === 401) {
    if (await forceRefresh()) {
      result = await rawBaseQuery(args, apiCtx, extra);
    }
    if (result.error && result.error.status === 401) {
      clearSession();
    }
  }
  return result;
};

export const api = createApi({
  reducerPath: "api",
  baseQuery,
  // "Poker", "Pipelines" and "StageTemplates" belong to plugins, whose endpoints are injected
  // into this slice (see each plugin's endpoints.ts). RTK Query requires a tag to be declared
  // on the base slice before an injected endpoint may use it, so a plugin can own its requests
  // but not yet its cache vocabulary - open question 3 in Specs/FrontendPlugins.md.
  tagTypes: ["Projects", "Boards", "Columns", "Swimlanes", "Cards", "Sprints", "Comments", "Members", "Users", "Me", "Links", "LinkTypes", "Poker", "Workflow", "Resources", "Requirements", "TestPlans", "TestRuns", "TestStepTemplates", "Pipelines", "StageTemplates", "Providers", "SystemPlugins", "ProjectPlugins", "PluginSettings", "AvailablePlugins", "Programs", "SystemUsers", "CardTypes"],
  endpoints: (build) => ({
    // ---- Projects ----
    getProjects: build.query<ProjectDto[], void>({
      query: () => "projects",
      providesTags: ["Projects"],
    }),
    getProject: build.query<ProjectDto, number>({
      query: (id) => `projects/${id}`,
      providesTags: (_r, _e, id) => [{ type: "Projects", id }],
    }),
    createProject: build.mutation<ProjectDto, CreateProjectDto>({
      query: (body) => ({ url: "projects", method: "POST", body }),
      invalidatesTags: ["Projects"],
    }),
    // What key a project would actually get. Keys are globally unique and a collision has always
    // been resolved by appending a number, silently; the create dialog asks this so it can say so
    // first. Tagged Projects so creating one re-checks rather than serving a stale answer.
    // projectId is the project being RENAMED, whose own key is not a collision with itself.
    getProjectKeyCheck: build.query<
      ProjectKeyCheckDto,
      { key?: string; name?: string; projectId?: number }
    >({
      query: ({ key, name, projectId }) => ({
        url: "projects/key-check",
        params: { key, name, projectId },
      }),
      providesTags: ["Projects"],
    }),
    updateProject: build.mutation<ProjectDto, { id: number; body: UpdateProjectDto }>({
      query: ({ id, body }) => ({ url: `projects/${id}`, method: "PUT", body }),
      // Plugin toggles change which providers a project sees.
      invalidatesTags: ["Projects", "LinkTypes", "ProjectPlugins", "Providers"],
    }),
    // System-enabled plugins and whether this project has them on (project admins only).
    getProjectPlugins: build.query<ProjectPluginDto[], number>({
      query: (id) => `projects/${id}/plugins`,
      providesTags: ["ProjectPlugins"],
    }),
    // A project admin narrowing a plugin here, and deciding whether it may act with NO user.
    setProjectPluginSettings: build.mutation<
      ProjectPluginDto,
      { projectId: number; name: string; withheldCapabilities: string[]; systemActorAllowed: boolean }
    >({
      query: ({ projectId, name, ...body }) => ({
        url: `projects/${projectId}/plugins/${encodeURIComponent(name)}`,
        method: "PUT",
        body,
      }),
      invalidatesTags: ["ProjectPlugins"],
    }),
    // Card types + capabilities for a project (built-ins + inherited custom types).
    getCardTypes: build.query<CardTypeDefinitionDto[], number>({
      query: (projectId) => `projects/${projectId}/card-types`,
      providesTags: ["CardTypes"],
    }),
    createCardType: build.mutation<CardTypeDefinitionDto, { projectId: number; body: UpsertCardTypeDto }>({
      query: ({ projectId, body }) => ({ url: `projects/${projectId}/card-types`, method: "POST", body }),
      invalidatesTags: ["CardTypes"],
    }),
    updateCardType: build.mutation<CardTypeDefinitionDto, { projectId: number; typeId: number; body: UpsertCardTypeDto }>({
      query: ({ projectId, typeId, body }) => ({ url: `projects/${projectId}/card-types/${typeId}`, method: "PUT", body }),
      // A rename/recolor changes how existing cards render, so refresh cards too.
      invalidatesTags: ["CardTypes", "Cards"],
    }),
    deleteCardType: build.mutation<void, { projectId: number; typeId: number }>({
      query: ({ projectId, typeId }) => ({ url: `projects/${projectId}/card-types/${typeId}`, method: "DELETE" }),
      invalidatesTags: ["CardTypes"],
    }),
    deleteProject: build.mutation<void, number>({
      query: (id) => ({ url: `projects/${id}`, method: "DELETE" }),
      invalidatesTags: ["Projects"],
    }),
    // Personal star pinning a project to the top of your dashboard.
    setProjectFavorite: build.mutation<void, { id: number; favorite: boolean }>({
      query: ({ id, favorite }) => ({
        url: `projects/${id}/favorite`,
        method: favorite ? "PUT" : "DELETE",
      }),
      invalidatesTags: (_r, _e, { id }) => ["Projects", { type: "Projects", id }],
    }),

    // ---- Boards ----
    getBoardsByProject: build.query<BoardDto[], number>({
      query: (projectId) => `boards?projectId=${projectId}`,
      providesTags: ["Boards"],
    }),
    getBoard: build.query<BoardDto, number>({
      query: (id) => `boards/${id}`,
      providesTags: ["Boards"],
    }),
    // A sprint's own board (its own columns), auto-provisioned on first view.
    getSprintBoard: build.query<BoardDto, number>({
      query: (sprintId) => `boards/for-sprint/${sprintId}`,
      providesTags: ["Boards"],
    }),
    // (Boards are created/removed server-side: the default project board at project
    // creation and each sprint's board on first view - the client never does either.)

    // ---- Columns ----
    getColumns: build.query<BoardColumnDto[], number>({
      query: (boardId) => `columns?boardId=${boardId}`,
      providesTags: ["Columns"],
    }),
    createColumn: build.mutation<BoardColumnDto, CreateBoardColumnDto>({
      query: (body) => ({ url: "columns", method: "POST", body }),
      invalidatesTags: ["Columns"],
    }),
    updateColumn: build.mutation<BoardColumnDto, { id: number; body: UpdateBoardColumnDto }>({
      query: ({ id, body }) => ({ url: `columns/${id}`, method: "PUT", body }),
      invalidatesTags: ["Columns"],
    }),
    deleteColumn: build.mutation<void, number>({
      query: (id) => ({ url: `columns/${id}`, method: "DELETE" }),
      invalidatesTags: ["Columns", "Cards"],
    }),

    // ---- Swimlanes ----
    getSwimlanes: build.query<SwimlaneDto[], number>({
      query: (boardId) => `swimlanes?boardId=${boardId}`,
      providesTags: ["Swimlanes"],
    }),
    createSwimlane: build.mutation<SwimlaneDto, CreateSwimlaneDto>({
      query: (body) => ({ url: "swimlanes", method: "POST", body }),
      invalidatesTags: ["Swimlanes"],
    }),
    deleteSwimlane: build.mutation<void, number>({
      query: (id) => ({ url: `swimlanes/${id}`, method: "DELETE" }),
      invalidatesTags: ["Swimlanes", "Cards"],
    }),

    // ---- Cards ----
    // Plugin-contributed card fields for a project (rendered generically by the editor).
    getCardFields: build.query<CardFieldContributorDto[], number>({
      query: (projectId) => `cards/fields?projectId=${projectId}`,
    }),
    getBacklog: build.query<CardDto[], number>({
      query: (projectId) => `cards?backlogProjectId=${projectId}`,
      providesTags: ["Cards"],
    }),
    getCardsBySprint: build.query<CardDto[], number>({
      query: (sprintId) => `cards?sprintId=${sprintId}`,
      providesTags: ["Cards"],
    }),
    // Scope changes recorded while the sprint was active. Card mutations append events, so
    // this rides the Cards tag to refetch alongside them.
    getSprintScopeEvents: build.query<SprintScopeEventDto[], number>({
      query: (sprintId) => `sprints/${sprintId}/scope-events`,
      providesTags: ["Cards"],
    }),
    getMyCards: build.query<CardDto[], void>({
      query: () => "cards?assignedToMe=true",
      providesTags: ["Cards"],
    }),
    getProjectCards: build.query<CardDto[], number>({
      query: (projectId) => `cards?projectId=${projectId}`,
      providesTags: ["Cards"],
    }),
    // The Epics browse hub: container cards with their contents rolled up, plus the no-epic
    // bucket. Rides the Cards tag because moving a card between epics changes these numbers.
    getProjectEpics: build.query<EpicsResultDto, number>({
      query: (projectId) => `cards/epics?projectId=${projectId}`,
      providesTags: ["Cards"],
    }),
    // One epic's work. Omit epicId for the "no epic" bucket.
    getEpicItems: build.query<CardDto[], { projectId: number; epicId?: number }>({
      query: ({ projectId, epicId }) =>
        `cards/epics/items?projectId=${projectId}${epicId != null ? `&epicId=${epicId}` : ""}`,
      providesTags: ["Cards"],
    }),
    // The Archive: closed work, or soft-deleted cards.
    getArchive: build.query<CardDto[], { projectId: number; scope: "closed" | "deleted" }>({
      query: ({ projectId, scope }) => `cards/archive?projectId=${projectId}&scope=${scope}`,
      providesTags: ["Cards"],
    }),
    // Brings a deleted card back, to the backlog - the recovery the settings page has always
    // promised and which had no implementation until now.
    restoreCard: build.mutation<CardDto, number>({
      query: (id) => ({ url: `cards/${id}/restore`, method: "POST" }),
      invalidatesTags: ["Cards", "Sprints"],
    }),
    // Typeahead: filtered and capped server-side so dropdowns never pull every card.
    // Omitting projectId searches ACROSS every project the caller can access (used for
    // cross-project dependency links).
    searchCards: build.query<CardDto[], { projectId?: number; search: string; type?: CardType; limit?: number }>({
      query: ({ projectId, search, type, limit }) =>
        `cards?search=${encodeURIComponent(search)}${projectId != null ? `&projectId=${projectId}` : ""}${type != null ? `&type=${type}` : ""}&limit=${limit ?? 20}`,
      providesTags: ["Cards"],
    }),
    // Advanced search (the /search page): filters + sort + paging over accessible projects.
    queryCards: build.query<
      QueryCardsResultDto,
      { projectId?: number; search?: string; type?: CardType; state?: string; assignedUserId?: string; tag?: string; sort?: string; order?: "asc" | "desc"; offset?: number; limit?: number }
    >({
      query: (p) => {
        const qs = new URLSearchParams();
        if (p.projectId != null) qs.set("projectId", String(p.projectId));
        if (p.search) qs.set("search", p.search);
        if (p.type != null) qs.set("type", String(p.type));
        if (p.state) qs.set("state", p.state);
        if (p.assignedUserId) qs.set("assignedUserId", p.assignedUserId);
        if (p.tag) qs.set("tag", p.tag);
        if (p.sort) qs.set("sort", p.sort);
        if (p.order) qs.set("order", p.order);
        if (p.offset) qs.set("offset", String(p.offset));
        if (p.limit) qs.set("limit", String(p.limit));
        return `cards/query?${qs.toString()}`;
      },
      providesTags: ["Cards"],
    }),
    // Board context menu: changes only the flag/blocked markers.
    flagCard: build.mutation<CardDto, { id: number; body: FlagCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}/flags`, method: "PUT", body }),
      invalidatesTags: ["Cards"],
    }),
    // Timeline drag: changes only the planned start/due dates.
    scheduleCard: build.mutation<CardDto, { id: number; body: ScheduleCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}/schedule`, method: "PUT", body }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    // Assignee-lane drag: changes only the assignee; every other field is preserved.
    assignCardUser: build.mutation<CardDto, { id: number; userId: string | null }>({
      query: ({ id, userId }) => ({ url: `cards/${id}/assignee`, method: "PUT", body: { userId } }),
      invalidatesTags: ["Cards"],
    }),
    // Epic-board drag: changes only the epic membership; every other field is preserved.
    // Epic membership feeds the program rollups, so "Programs" refetches too.
    assignCardEpic: build.mutation<CardDto, { id: number; epicId: number | null }>({
      query: ({ id, epicId }) => ({ url: `cards/${id}/epic`, method: "PUT", body: { epicId } }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    // Program timeline: changes only the Program Epic parent (the bulk-assign workflow).
    assignCardProgramEpic: build.mutation<CardDto, { id: number; programEpicId: number | null }>({
      query: ({ id, programEpicId }) => ({ url: `cards/${id}/program-epic`, method: "PUT", body: { programEpicId } }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    // ---- Subtasks (a card's ParentId children) ----
    getSubtasks: build.query<CardDto[], number>({
      query: (parentId) => `cards/${parentId}/subtasks`,
      providesTags: ["Cards"],
    }),
    // Sets (or clears, with null) a card's subtask parent.
    assignCardParent: build.mutation<CardDto, { id: number; parentId: number | null }>({
      query: ({ id, parentId }) => ({ url: `cards/${id}/parent`, method: "PUT", body: { parentId } }),
      invalidatesTags: ["Cards"],
    }),
    // Narrow state-only update (e.g. checking a subtask off) - avoids a full-replace update.
    setCardState: build.mutation<CardDto, { id: number; state: string }>({
      query: ({ id, state }) => ({ url: `cards/${id}/state`, method: "PUT", body: { state } }),
      invalidatesTags: ["Cards"],
    }),

    // ---- Task import and export (Specs/ImportExport.md) ----
    // The export DOWNLOAD is not here: it returns a file rather than JSON, so it goes through
    // taskTransfer.ts. What lives here is the count the export dialog shows before anyone
    // downloads anything, and the two halves of an import.
    getTaskExportCount: build.query<TaskExportCountDto, { projectId: number; params: Record<string, string> }>({
      query: ({ projectId, params }) => ({ url: `projects/${projectId}/tasks/export/count`, params }),
      providesTags: ["Cards"],
    }),
    // A mutation, not a query: it POSTs the file and must never be served from a cache - the
    // answer depends on the project as it is right now.
    previewTaskImport: build.mutation<
      ImportPreviewDto,
      { projectId: number; document: unknown; decisions: ImportDecisionsDto }
    >({
      query: ({ projectId, document, decisions }) => ({
        url: `projects/${projectId}/tasks/import/preview`,
        method: "POST",
        body: { document, decisions },
      }),
    }),
    importTasks: build.mutation<
      ImportResultDto,
      { projectId: number; document: unknown; decisions: ImportDecisionsDto }
    >({
      query: ({ projectId, document, decisions }) => ({
        url: `projects/${projectId}/tasks/import`,
        method: "POST",
        body: { document, decisions },
      }),
      // One import touches work items, their comments and links, and the scope of any sprint it
      // joined - so everything that renders those has to be re-read.
      invalidatesTags: ["Cards", "Comments", "Links", "Sprints", "Resources"],
    }),

    // ---- Card links ----
    getCardLinks: build.query<CardLinkDto[], number>({
      query: (cardId) => `cardlinks?cardId=${cardId}`,
      providesTags: ["Links"],
    }),
    addCardLink: build.mutation<CardLinkDto, CreateCardLinkDto>({
      query: (body) => ({ url: "cardlinks", method: "POST", body }),
      invalidatesTags: ["Links"],
    }),
    deleteCardLink: build.mutation<void, number>({
      query: (id) => ({ url: `cardlinks/${id}`, method: "DELETE" }),
      invalidatesTags: ["Links"],
    }),

    // ---- Reference graph (resources) ----
    // Cards AND requirements reference anything a provider plugin resolves: Gitea PRs/issues,
    // Wiki.js pages, other work items, plain URLs. The subject is just a route segment, so
    // future entity types slot in without new endpoints. Providers are listed dynamically so
    // new backend plugins appear here with zero frontend changes.
    getResourceProviders: build.query<ResourceProviderDto[], number | undefined>({
      // With a projectId the server drops plugins that project turned off, so plugin UI
      // (chips, wiki tabs, search hints) hides per project.
      query: (projectId) => (projectId != null ? `resources/providers?projectId=${projectId}` : "resources/providers"),
      providesTags: ["Providers"],
    }),
    // Typeahead: confirm a reference exists (with live title/status) before attaching it.
    searchResources: build.query<ResourceSearchResultDto[], { projectId: number; q: string }>({
      query: ({ projectId, q }) => `resources/search?projectId=${projectId}&q=${encodeURIComponent(q)}`,
    }),
    // ---- Source control (IRepositoryProvider plugins, e.g. Gitea) ----
    getEntityResources: build.query<ResourceLinkDto[], { subject: ResourceSubjectType; id: number }>({
      query: ({ subject, id }) => `resources/${subject}/${id}`,
      providesTags: ["Resources"],
    }),
    attachEntityResource: build.mutation<
      ResourceLinkDto,
      { subject: ResourceSubjectType; id: number; body: AttachResourceDto }
    >({
      query: ({ subject, id, body }) => ({ url: `resources/${subject}/${id}`, method: "POST", body }),
      invalidatesTags: ["Resources"],
    }),
    detachResource: build.mutation<void, number>({
      query: (linkId) => ({ url: `resources/links/${linkId}`, method: "DELETE" }),
      invalidatesTags: ["Resources"],
    }),
    refreshResource: build.mutation<ResourceRefDto, number>({
      query: (refId) => ({ url: `resources/${refId}/refresh`, method: "POST" }),
      invalidatesTags: ["Resources"],
    }),
    // A resource's live body via its provider plugin (e.g. wiki page markdown).
    getResourceContent: build.query<ResourceContentDto, number>({
      query: (refId) => `resources/${refId}/content`,
      providesTags: ["Resources"],
    }),
    // Ensure + link the requirement's wiki page (seeded with its markdown, under the
    // project's root node); returns view/edit URLs. Served by the Wiki.js plugin's own
    // controller - the client supplies the document content it is already editing.

    // ---- Requirements ----
    getRequirements: build.query<RequirementDto[], number>({
      query: (projectId) => `requirements?projectId=${projectId}`,
      providesTags: ["Requirements"],
    }),
    // One requirement, for its own editor route (deep links / refresh land here).
    getRequirement: build.query<RequirementDto, number>({
      query: (id) => `requirements/${id}`,
      providesTags: ["Requirements"],
    }),
    createRequirement: build.mutation<RequirementDto, CreateRequirementDto>({
      query: (body) => ({ url: "requirements", method: "POST", body }),
      invalidatesTags: ["Requirements"],
    }),
    updateRequirement: build.mutation<RequirementDto, { id: number; body: UpdateRequirementDto }>({
      query: ({ id, body }) => ({ url: `requirements/${id}`, method: "PUT", body }),
      // Requirement refs cache their title/status in the graph, so refresh those rows too.
      invalidatesTags: ["Requirements", "Resources"],
    }),
    deleteRequirement: build.mutation<void, number>({
      query: (id) => ({ url: `requirements/${id}`, method: "DELETE" }),
      invalidatesTags: ["Requirements", "Resources"],
    }),

    // ---- Test plans ----
    getTestPlans: build.query<TestPlanDto[], number>({
      query: (projectId) => `testplans?projectId=${projectId}`,
      providesTags: ["TestPlans"],
    }),
    // Single plan WITH its steps (the list omits them - steps carry images).
    getTestPlan: build.query<TestPlanDto, number>({
      query: (id) => `testplans/${id}`,
      providesTags: ["TestPlans"],
    }),
    createTestPlan: build.mutation<TestPlanDto, CreateTestPlanDto>({
      query: (body) => ({ url: "testplans", method: "POST", body }),
      invalidatesTags: ["TestPlans"],
    }),
    updateTestPlan: build.mutation<TestPlanDto, { id: number; body: UpdateTestPlanDto }>({
      query: ({ id, body }) => ({ url: `testplans/${id}`, method: "PUT", body }),
      // Test plan refs cache their title/status in the graph, so refresh those rows too.
      invalidatesTags: ["TestPlans", "Resources"],
    }),
    // Replaces the plan's ordered step list (the editor saves it whole).
    saveTestPlanSteps: build.mutation<TestPlanStepDto[], { id: number; steps: SaveTestPlanStepDto[] }>({
      query: ({ id, steps }) => ({ url: `testplans/${id}/steps`, method: "PUT", body: { steps } }),
      invalidatesTags: ["TestPlans"],
    }),

    // ---- Test step library (reusable step sets) ----
    getTestStepTemplates: build.query<TestStepTemplateDto[], number>({
      query: (projectId) => `teststeptemplates?projectId=${projectId}`,
      providesTags: ["TestStepTemplates"],
    }),
    createTestStepTemplate: build.mutation<TestStepTemplateDto, CreateTestStepTemplateDto>({
      query: (body) => ({ url: "teststeptemplates", method: "POST", body }),
      invalidatesTags: ["TestStepTemplates"],
    }),
    updateTestStepTemplate: build.mutation<TestStepTemplateDto, { id: number; body: UpdateTestStepTemplateDto }>({
      query: ({ id, body }) => ({ url: `teststeptemplates/${id}`, method: "PUT", body }),
      // Editing a set changes every plan that references it (rendered steps + effective counts).
      invalidatesTags: ["TestStepTemplates", "TestPlans"],
    }),
    deleteTestStepTemplate: build.mutation<void, number>({
      query: (id) => ({ url: `teststeptemplates/${id}`, method: "DELETE" }),
      invalidatesTags: ["TestStepTemplates"],
    }),

    // ---- Test runs (manual executions; steps snapshotted at start) ----
    getTestRuns: build.query<TestRunDto[], { testPlanId?: number; projectId?: number }>({
      query: ({ testPlanId, projectId }) =>
        testPlanId != null ? `testruns?testPlanId=${testPlanId}` : `testruns?projectId=${projectId}`,
      providesTags: ["TestRuns"],
    }),
    getTestRun: build.query<TestRunDto, number>({
      query: (id) => `testruns/${id}`,
      providesTags: ["TestRuns"],
    }),
    startTestRun: build.mutation<TestRunDto, { testPlanId: number }>({
      query: (body) => ({ url: "testruns", method: "POST", body }),
      // A new run changes the plan's last-run summary on the browse list.
      invalidatesTags: ["TestRuns", "TestPlans", "Resources"],
    }),
    updateTestRun: build.mutation<TestRunDto, { id: number; body: UpdateTestRunDto }>({
      query: ({ id, body }) => ({ url: `testruns/${id}`, method: "PUT", body }),
      // Run refs cache their status in the graph, and the plan's last-run summary changes.
      invalidatesTags: ["TestRuns", "TestPlans", "Resources"],
    }),
    updateTestRunStep: build.mutation<TestRunStepDto, { stepId: number; body: UpdateTestRunStepDto }>({
      query: ({ stepId, body }) => ({ url: `testruns/steps/${stepId}`, method: "PUT", body }),
      invalidatesTags: ["TestRuns"],
    }),
    deleteTestRun: build.mutation<void, number>({
      query: (id) => ({ url: `testruns/${id}`, method: "DELETE" }),
      invalidatesTags: ["TestRuns", "TestPlans", "Resources"],
    }),

    deleteTestPlan: build.mutation<void, number>({
      query: (id) => ({ url: `testplans/${id}`, method: "DELETE" }),
      invalidatesTags: ["TestPlans", "Resources"],
    }),

    // ---- System administration (realm-admin only) ----
    getSystemPlugins: build.query<PluginStateDto[], void>({
      query: () => "system/plugins",
      providesTags: ["SystemPlugins"],
    }),
    setPluginEnabled: build.mutation<PluginStateDto, { name: string; enabled: boolean }>({
      query: ({ name, enabled }) => ({
        url: `system/plugins/${encodeURIComponent(name)}`,
        method: "PUT",
        body: { enabled },
      }),
      // Toggling changes which providers exist and how references resolve/search.
      invalidatesTags: ["SystemPlugins", "Providers", "Resources"],
    }),
    // ---- Installing plugins (Specs/PluginInstallation.md) --------------------------------
    // What the configured catalogs offer, merged with what is installed. One query rather than
    // two, because every interesting state is a relation between them.
    getAvailablePlugins: build.query<AvailablePluginsDto, void>({
      query: () => "system/plugins/available",
      providesTags: ["AvailablePlugins"],
    }),
    installPlugin: build.mutation<
      { installed: boolean; version?: string; message: string; restartRequired?: boolean },
      { packageId: string; version?: string }
    >({
      query: (body) => ({ url: "system/plugins/install", method: "POST", body }),
      // The frontend half is live immediately (the manifest endpoint reads the directory per
      // request), so the plugin list and the providers change without a restart. The backend
      // half does not - which is what the response says and the banner keeps saying.
      invalidatesTags: ["AvailablePlugins", "SystemPlugins", "Providers", "Resources"],
    }),

    uninstallPlugin: build.mutation<{ removed: boolean; message: string }, { packageId: string }>({
      query: ({ packageId }) => ({
        url: `system/plugins/${encodeURIComponent(packageId)}`,
        method: "DELETE",
      }),
      // The frontend half disappears at once, so the providers and the plugin list change now
      // even though the server half runs until the restart.
      invalidatesTags: ["AvailablePlugins", "SystemPlugins", "Providers", "Resources"],
    }),
    restartApi: build.mutation<{ restarting: boolean; message: string }, void>({
      query: () => ({ url: "system/plugins/restart", method: "POST" }),
    }),

    // Adding a catalog decides which publishers this server offers code from. A system-admin
    // action, but not a new power - installing a plugin is already arbitrary code execution here.
    addPluginCatalog: build.mutation<AvailablePluginsDto, { url: string }>({
      query: (body) => ({ url: "system/plugins/catalogs", method: "POST", body }),
      invalidatesTags: ["AvailablePlugins"],
    }),
    removePluginCatalog: build.mutation<AvailablePluginsDto, { url: string }>({
      query: ({ url }) => ({
        url: `system/plugins/catalogs?url=${encodeURIComponent(url)}`,
        method: "DELETE",
      }),
      invalidatesTags: ["AvailablePlugins"],
    }),

    // ---- Plugin settings (Specs/FrontendPlugins.md) --------------------------------------
    // Named ...SettingValues, not ...Settings: setProjectPluginSettings above already exists
    // and means something else entirely (which capabilities a project withholds from a
    // plugin). Two endpoints one letter apart, doing unrelated things, is worse than verbose.
    //
    // One pair of hooks per scope rather than one with a nullable projectId: the two have
    // different permissions and different cache lifetimes, and merging them would mean a
    // project admin's write invalidating every other project's cache.
    getSystemPluginSettingValues: build.query<PluginSettingsDto, string>({
      query: (name) => `system/plugins/${encodeURIComponent(name)}/settings`,
      providesTags: (_r, _e, name) => [{ type: "PluginSettings" as const, id: `system:${name}` }],
    }),
    setSystemPluginSettingValues: build.mutation<
      PluginSettingsDto, { name: string; values: Record<string, string | null> }
    >({
      query: ({ name, values }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/settings`,
        method: "PUT",
        body: { values },
      }),
      // Providers read these per request, so a saved value changes how references resolve.
      invalidatesTags: (_r, _e, { name }) =>
        [{ type: "PluginSettings" as const, id: `system:${name}` }, "Providers", "Resources"],
    }),
    resetSystemPluginSettingValue: build.mutation<PluginSettingsDto, { name: string; key: string }>({
      query: ({ name, key }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/settings/${encodeURIComponent(key)}`,
        method: "DELETE",
      }),
      invalidatesTags: (_r, _e, { name }) =>
        [{ type: "PluginSettings" as const, id: `system:${name}` }, "Providers", "Resources"],
    }),
    getProjectPluginSettingValues: build.query<
      PluginSettingsDto, { projectId: number; name: string }
    >({
      query: ({ projectId, name }) =>
        `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings`,
      providesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }],
    }),
    setProjectPluginSettingValues: build.mutation<
      PluginSettingsDto, { projectId: number; name: string; values: Record<string, string | null> }
    >({
      query: ({ projectId, name, values }) => ({
        url: `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings`,
        method: "PUT",
        body: { values },
      }),
      invalidatesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }, "Providers", "Resources"],
    }),
    resetProjectPluginSettingValue: build.mutation<
      PluginSettingsDto, { projectId: number; name: string; key: string }
    >({
      query: ({ projectId, name, key }) => ({
        url: `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings/${encodeURIComponent(key)}`,
        method: "DELETE",
      }),
      invalidatesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }, "Providers", "Resources"],
    }),

    // Approve what a plugin may do with core data. Recorded against its CURRENT request, so a
    // plugin that later asks for more needs approving again.
    setPluginGrants: build.mutation<PluginStateDto, { name: string; capabilities: string[] }>({
      query: ({ name, capabilities }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/grants`,
        method: "PUT",
        body: { capabilities },
      }),
      invalidatesTags: ["SystemPlugins", "ProjectPlugins"],
    }),

    // ---- Workflows (per project, per card type; New/Closed are fixed) ----
    getWorkflow: build.query<WorkflowStateDto[], { projectId: number; cardType: CardType }>({
      query: ({ projectId, cardType }) => `projects/${projectId}/workflow?cardType=${cardType}`,
      providesTags: ["Workflow"],
    }),
    addWorkflowState: build.mutation<WorkflowStateDto, { projectId: number; body: CreateWorkflowStateDto }>({
      query: ({ projectId, body }) => ({ url: `projects/${projectId}/workflow`, method: "POST", body }),
      invalidatesTags: ["Workflow"],
    }),
    deleteWorkflowState: build.mutation<void, { projectId: number; stateId: number }>({
      query: ({ projectId, stateId }) => ({ url: `projects/${projectId}/workflow/${stateId}`, method: "DELETE" }),
      invalidatesTags: ["Workflow"],
    }),

    // ---- Link types (application-level: built-ins + custom) ----
    getLinkTypes: build.query<LinkTypeDto[], void>({
      query: () => "linktypes",
      providesTags: ["LinkTypes"],
    }),
    addLinkType: build.mutation<LinkTypeDto, CreateLinkTypeDto>({
      query: (body) => ({ url: "linktypes", method: "POST", body }),
      invalidatesTags: ["LinkTypes"],
    }),
    deleteLinkType: build.mutation<void, number>({
      query: (id) => ({ url: `linktypes/${id}`, method: "DELETE" }),
      invalidatesTags: ["LinkTypes", "Links"],
    }),
    // Ref lookup backing the human-readable /cards/LAND-1 URLs.
    getCardByRef: build.query<CardDto, string>({
      query: (cardRef) => `cards/by-ref/${encodeURIComponent(cardRef)}`,
      providesTags: ["Cards"],
    }),
    getCard: build.query<CardDto, number>({
      query: (id) => `cards/${id}`,
      providesTags: ["Cards"],
    }),
    // Card create/update/delete/move also invalidate "Programs": program timelines and
    // dashboards show the cards themselves plus task-completion rollups, and moving a card
    // into a Closed column changes those counts.
    createCard: build.mutation<CardDto, CreateCardDto>({
      query: (body) => ({ url: "cards", method: "POST", body }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    updateCard: build.mutation<CardDto, { id: number; body: UpdateCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}`, method: "PUT", body }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    moveCard: build.mutation<CardDto, { id: number; body: MoveCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}/move`, method: "PUT", body }),
      invalidatesTags: ["Cards", "Programs"],
    }),
    // List drag on the backlog/epics pages: repositions the card in the project ordering.
    reorderCard: build.mutation<CardDto, { id: number; body: ReorderCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}/reorder`, method: "PUT", body }),
      invalidatesTags: ["Cards"],
    }),
    // Planning drag: changes only the sprint; every other field is preserved server-side.
    assignCardSprint: build.mutation<CardDto, { id: number; sprintId: number | null }>({
      query: ({ id, sprintId }) => ({ url: `cards/${id}/sprint`, method: "PUT", body: { sprintId } }),
      invalidatesTags: ["Cards"],
    }),
    deleteCard: build.mutation<void, number>({
      query: (id) => ({ url: `cards/${id}`, method: "DELETE" }),
      invalidatesTags: ["Cards", "Programs"],
    }),

    // ---- Sprints ----
    getSprints: build.query<SprintDto[], number>({
      query: (projectId) => `sprints?projectId=${projectId}`,
      providesTags: ["Sprints"],
    }),
    // Single sprint, for the /sprints/{id} route. Rides Cards as well as Sprints: the detail's
    // header counts change when work moves in or out of it.
    getSprint: build.query<SprintDto, number>({
      query: (id) => `sprints/${id}`,
      providesTags: ["Sprints", "Cards"],
    }),
    createSprint: build.mutation<SprintDto, CreateSprintDto>({
      query: (body) => ({ url: "sprints", method: "POST", body }),
      invalidatesTags: ["Sprints"],
    }),
    updateSprint: build.mutation<SprintDto, { id: number; body: UpdateSprintDto }>({
      query: ({ id, body }) => ({ url: `sprints/${id}`, method: "PUT", body }),
      invalidatesTags: ["Sprints"],
    }),
    activateSprint: build.mutation<SprintDto, number>({
      query: (id) => ({ url: `sprints/${id}/activate`, method: "POST" }),
      invalidatesTags: ["Sprints", "Cards"],
    }),
    completeSprint: build.mutation<SprintDto, number>({
      query: (id) => ({ url: `sprints/${id}/complete`, method: "POST" }),
      invalidatesTags: ["Sprints", "Cards"],
    }),

    // ---- Comments ----
    getComments: build.query<CardCommentDto[], number>({
      query: (cardId) => `comments?cardId=${cardId}`,
      providesTags: ["Comments"],
    }),
    addComment: build.mutation<CardCommentDto, CreateCommentDto>({
      query: (body) => ({ url: "comments", method: "POST", body }),
      invalidatesTags: ["Comments", "Cards"],
    }),

    // ---- Members ----
    getMembers: build.query<ProjectMemberDto[], number>({
      query: (projectId) => `projects/${projectId}/members`,
      providesTags: ["Members"],
    }),
    addMember: build.mutation<ProjectMemberDto, { projectId: number; body: AddProjectMemberDto }>({
      query: ({ projectId, body }) => ({ url: `projects/${projectId}/members`, method: "POST", body }),
      invalidatesTags: ["Members"],
    }),
    updateMemberRole: build.mutation<void, { projectId: number; userId: string; role: ProjectRole }>({
      query: ({ projectId, userId, role }) => ({
        url: `projects/${projectId}/members/${userId}`,
        method: "PUT",
        body: { role },
      }),
      invalidatesTags: ["Members"],
    }),
    removeMember: build.mutation<void, { projectId: number; userId: string }>({
      query: ({ projectId, userId }) => ({ url: `projects/${projectId}/members/${userId}`, method: "DELETE" }),
      invalidatesTags: ["Members"],
    }),

    // ---- Users ----
    // Typeahead: filtered and capped server-side so dropdowns never pull the whole user table.
    // ---- Programs ----
    getProgramTimeline: build.query<ProgramTimelineDto, number>({
      query: (programId) => `programs/${programId}/timeline`,
      providesTags: (_r, _e, id) => [{ type: "Programs", id }],
    }),
    getProgramChildren: build.query<ProjectDto[], number>({
      query: (programId) => `programs/${programId}/children`,
      providesTags: (_r, _e, id) => [{ type: "Programs", id }],
    }),
    getProgramReport: build.query<ProgramReportDto, number>({
      query: (programId) => `programs/${programId}/report`,
      providesTags: (_r, _e, id) => [{ type: "Programs", id }],
    }),
    attachProgramChild: build.mutation<void, { programId: number; childProjectId: number }>({
      query: ({ programId, childProjectId }) => ({
        url: `programs/${programId}/children`,
        method: "POST",
        body: { childProjectId },
      }),
      invalidatesTags: (_r, _e, a) => [{ type: "Programs", id: a.programId }, "Projects"],
    }),
    detachProgramChild: build.mutation<void, { programId: number; childProjectId: number }>({
      query: ({ programId, childProjectId }) => ({
        url: `programs/${programId}/children/${childProjectId}`,
        method: "DELETE",
      }),
      invalidatesTags: (_r, _e, a) => [{ type: "Programs", id: a.programId }, "Projects"],
    }),

    // ---- System users (creator permissions) ----
    getSystemUsers: build.query<UserDto[], void>({
      query: () => "system/users",
      providesTags: ["SystemUsers"],
    }),
    setUserPermissions: build.mutation<UserDto, { id: string; body: SetUserPermissionsDto }>({
      query: ({ id, body }) => ({ url: `system/users/${id}/permissions`, method: "PUT", body }),
      invalidatesTags: ["SystemUsers"],
    }),

    getUsers: build.query<UserDto[], string | void>({
      query: (search) => `users?search=${encodeURIComponent(search ?? "")}&limit=20`,
      providesTags: ["Users"],
    }),
    getMe: build.query<UserDto, void>({
      query: () => "users/me",
      providesTags: ["Me"],
    }),
    updateMe: build.mutation<UserDto, UpdateProfileDto>({
      query: (body) => ({ url: "users/me", method: "PUT", body }),
      invalidatesTags: ["Me", "Members", "Cards"],
    }),
  }),
});

export const {
  useGetTaskExportCountQuery,
  usePreviewTaskImportMutation,
  useImportTasksMutation,
  useGetProjectsQuery,
  useGetProjectQuery,
  useGetProjectKeyCheckQuery,
  useCreateProjectMutation,
  useUpdateProjectMutation,
  useDeleteProjectMutation,
  useSetProjectFavoriteMutation,
  useGetCardTypesQuery,
  useCreateCardTypeMutation,
  useUpdateCardTypeMutation,
  useDeleteCardTypeMutation,
  useGetBoardsByProjectQuery,
  useGetBoardQuery,
  useGetSprintBoardQuery,
  useGetColumnsQuery,
  useCreateColumnMutation,
  useUpdateColumnMutation,
  useDeleteColumnMutation,
  useGetSwimlanesQuery,
  useCreateSwimlaneMutation,
  useDeleteSwimlaneMutation,
  useGetBacklogQuery,
  useGetCardsBySprintQuery,
  useGetSprintScopeEventsQuery,
  useGetMyCardsQuery,
  useGetProjectCardsQuery,
  useGetProjectEpicsQuery,
  useGetEpicItemsQuery,
  useGetArchiveQuery,
  useRestoreCardMutation,
  useSearchCardsQuery,
  useQueryCardsQuery,
  useGetCardQuery,
  useGetCardByRefQuery,
  useLazyGetCardQuery,
  useAssignCardEpicMutation,
  useGetSubtasksQuery,
  useAssignCardParentMutation,
  useSetCardStateMutation,
  useAssignCardUserMutation,
  useScheduleCardMutation,
  useFlagCardMutation,
  useGetCardLinksQuery,
  useAddCardLinkMutation,
  useDeleteCardLinkMutation,
  useGetResourceProvidersQuery,
  useGetProjectPluginsQuery,
  useSearchResourcesQuery,
  useGetEntityResourcesQuery,
  useAttachEntityResourceMutation,
  useDetachResourceMutation,
  useRefreshResourceMutation,
  useGetResourceContentQuery,
  useGetRequirementsQuery,
  useGetRequirementQuery,
  useGetTestPlansQuery,
  useGetTestPlanQuery,
  useSaveTestPlanStepsMutation,
  useGetTestStepTemplatesQuery,
  useCreateTestStepTemplateMutation,
  useUpdateTestStepTemplateMutation,
  useDeleteTestStepTemplateMutation,
  useGetTestRunsQuery,
  useGetTestRunQuery,
  useStartTestRunMutation,
  useUpdateTestRunMutation,
  useUpdateTestRunStepMutation,
  useDeleteTestRunMutation,
  useCreateTestPlanMutation,
  useUpdateTestPlanMutation,
  useDeleteTestPlanMutation,
  useCreateRequirementMutation,
  useUpdateRequirementMutation,
  useDeleteRequirementMutation,
  useGetSystemPluginsQuery,
  useSetPluginEnabledMutation,
  useSetPluginGrantsMutation,
  useSetProjectPluginSettingsMutation,
  // Declared plugin settings (Specs/FrontendPlugins.md). "SettingValues" to keep them apart from
  // useSetProjectPluginSettingsMutation above, which is capability narrowing.
  useGetAvailablePluginsQuery,
  useInstallPluginMutation,
  useUninstallPluginMutation,
  useRestartApiMutation,
  useAddPluginCatalogMutation,
  useRemovePluginCatalogMutation,
  useGetSystemPluginSettingValuesQuery,
  useSetSystemPluginSettingValuesMutation,
  useResetSystemPluginSettingValueMutation,
  useGetProjectPluginSettingValuesQuery,
  useSetProjectPluginSettingValuesMutation,
  useResetProjectPluginSettingValueMutation,
  useGetLinkTypesQuery,
  useAddLinkTypeMutation,
  useDeleteLinkTypeMutation,
  useCreateCardMutation,
  useUpdateCardMutation,
  useMoveCardMutation,
  useReorderCardMutation,
  useGetWorkflowQuery,
  useAddWorkflowStateMutation,
  useDeleteWorkflowStateMutation,
  useAssignCardSprintMutation,
  useDeleteCardMutation,
  useGetSprintsQuery,
  useGetSprintQuery,
  useCreateSprintMutation,
  useUpdateSprintMutation,
  useActivateSprintMutation,
  useCompleteSprintMutation,
  useGetCommentsQuery,
  useAddCommentMutation,
  useGetCardFieldsQuery,
  useGetMembersQuery,
  useAddMemberMutation,
  useUpdateMemberRoleMutation,
  useRemoveMemberMutation,
  useGetProgramTimelineQuery,
  useGetProgramChildrenQuery,
  useGetProgramReportQuery,
  useAttachProgramChildMutation,
  useDetachProgramChildMutation,
  useAssignCardProgramEpicMutation,
  useGetSystemUsersQuery,
  useSetUserPermissionsMutation,
  useGetUsersQuery,
  useGetMeQuery,
  useUpdateMeMutation,
} = api;
