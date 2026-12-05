/**
 * Work items, their links, checklists and comments.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import { CardType } from "../../types";
import type { CardCommentDto, CardDto, CardFieldContributorDto, CardLinkDto, ChecklistItemDto, PlanPreviewDto, CreateCardDto, CreateCardLinkDto, CreateCommentDto, EpicsResultDto, FlagCardDto, MoveCardDto, QueryCardsResultDto, ReorderCardDto, ScheduleCardDto, SprintScopeEventDto, UpdateCardDto, UpdateCardLinkDto } from "../../types";

export const cardsApi = api.injectEndpoints({
  endpoints: (build) => ({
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
    // One container's work; with no epicId the work in no container at all, or, given levelId,
    // the work in no container on that level.
    getEpicItems: build.query<CardDto[], { projectId: number; epicId?: number; levelId?: number }>({
      query: ({ projectId, epicId, levelId }) =>
        `cards/epics/items?projectId=${projectId}${epicId != null ? `&epicId=${epicId}` : levelId != null ? `&levelId=${levelId}` : ""}`,
      providesTags: ["Cards"],
    }),
    // The Archive: closed work, or soft-deleted cards.
    getArchive: build.query<CardDto[], { projectId: number; scope: "closed" | "deleted" }>({
      query: ({ projectId, scope }) => `cards/archive?projectId=${projectId}&scope=${scope}`,
      providesTags: ["Cards"],
    }),
    // Brings a deleted card back, to the backlog - the recovery the settings page promises.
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
    // Sets (or clears, with null) a card's parent.
    assignCardParent: build.mutation<CardDto, { id: number; parentId: number | null }>({
      query: ({ id, parentId }) => ({ url: `cards/${id}/parent`, method: "PUT", body: { parentId } }),
      invalidatesTags: ["Cards"],
    }),
    // Narrow state-only update - avoids a full-replace update.
    setCardState: build.mutation<CardDto, { id: number; state: string }>({
      query: ({ id, state }) => ({ url: `cards/${id}/state`, method: "PUT", body: { state } }),
      invalidatesTags: ["Cards"],
    }),

    // ---- Planning a container ----
    // What planning a plannable container into a sprint (null: the backlog) would do.
    getPlanPreview: build.query<PlanPreviewDto, { id: number; sprintId: number | null }>({
      query: ({ id, sprintId }) => `cards/${id}/plan${sprintId != null ? `?sprintId=${sprintId}` : ""}`,
      providesTags: ["Cards"],
    }),
    planContainer: build.mutation<PlanPreviewDto, { id: number; sprintId: number | null }>({
      query: ({ id, sprintId }) => ({ url: `cards/${id}/plan`, method: "PUT", body: { sprintId } }),
      invalidatesTags: ["Cards", "Programs"],
    }),

    // ---- Checklists ----
    // A change to the list also changes the card's done/total counts, which every card query
    // carries, so those refetch too. A new order changes no count.
    getChecklist: build.query<ChecklistItemDto[], number>({
      query: (cardId) => `cards/${cardId}/checklist`,
      providesTags: (_result, _error, cardId) => [{ type: "Checklist", id: cardId }],
    }),
    addChecklistItem: build.mutation<ChecklistItemDto, { cardId: number; title: string }>({
      query: ({ cardId, title }) => ({ url: `cards/${cardId}/checklist`, method: "POST", body: { title } }),
      invalidatesTags: (_result, _error, { cardId }) => [{ type: "Checklist", id: cardId }, "Cards"],
    }),
    updateChecklistItem: build.mutation<
      ChecklistItemDto,
      { cardId: number; itemId: number; title?: string; isDone?: boolean }
    >({
      query: ({ cardId, itemId, title, isDone }) => ({
        url: `cards/${cardId}/checklist/${itemId}`,
        method: "PATCH",
        body: { title, isDone },
      }),
      invalidatesTags: (_result, _error, { cardId }) => [{ type: "Checklist", id: cardId }, "Cards"],
    }),
    deleteChecklistItem: build.mutation<void, { cardId: number; itemId: number }>({
      query: ({ cardId, itemId }) => ({ url: `cards/${cardId}/checklist/${itemId}`, method: "DELETE" }),
      invalidatesTags: (_result, _error, { cardId }) => [{ type: "Checklist", id: cardId }, "Cards"],
    }),
    reorderChecklist: build.mutation<ChecklistItemDto[], { cardId: number; itemIds: number[] }>({
      query: ({ cardId, itemIds }) => ({ url: `cards/${cardId}/checklist/order`, method: "PUT", body: { itemIds } }),
      invalidatesTags: (_result, _error, { cardId }) => [{ type: "Checklist", id: cardId }],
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
    // Retype a link, swap its ends, or both, in one request (the dependency graph's arrow bar).
    updateCardLink: build.mutation<CardLinkDto, { id: number } & UpdateCardLinkDto>({
      query: ({ id, ...body }) => ({ url: `cardlinks/${id}`, method: "PUT", body }),
      invalidatesTags: ["Links"],
    }),
    deleteCardLink: build.mutation<void, number>({
      query: (id) => ({ url: `cardlinks/${id}`, method: "DELETE" }),
      invalidatesTags: ["Links"],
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

  }),
});

export const {
  useGetCardFieldsQuery,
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
  useFlagCardMutation,
  useScheduleCardMutation,
  useAssignCardUserMutation,
  useAssignCardEpicMutation,
  useAssignCardProgramEpicMutation,
  useAssignCardParentMutation,
  useSetCardStateMutation,
  useGetPlanPreviewQuery,
  usePlanContainerMutation,
  useGetChecklistQuery,
  useAddChecklistItemMutation,
  useUpdateChecklistItemMutation,
  useDeleteChecklistItemMutation,
  useReorderChecklistMutation,
  useGetCardLinksQuery,
  useAddCardLinkMutation,
  useDeleteCardLinkMutation,
  useUpdateCardLinkMutation,
  useGetCommentsQuery,
  useAddCommentMutation,
  useGetCardByRefQuery,
  useGetCardQuery,
  useCreateCardMutation,
  useUpdateCardMutation,
  useMoveCardMutation,
  useReorderCardMutation,
  useAssignCardSprintMutation,
  useDeleteCardMutation,
  useLazyGetCardQuery,
} = cardsApi;
