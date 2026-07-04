import { createApi, fetchBaseQuery, type BaseQueryFn } from "@reduxjs/toolkit/query/react";
import type { FetchArgs, FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { clearSession, getAccessToken } from "../auth";
import { config } from "../config";
import type {
  AddProjectMemberDto,
  BoardColumnDto,
  BoardDto,
  CardCommentDto,
  CardDto,
  CardLinkDto,
  CardType,
  CreateCardLinkDto,
  CreateLinkTypeDto,
  LinkTypeDto,
  PokerStateDto,
  UpdateProjectDto,
  UpdateSprintDto,
  CreateBoardColumnDto,
  CreateBoardDto,
  CreateCardDto,
  CreateCommentDto,
  FlagCardDto,
  CreateWorkflowStateDto,
  CreateProjectDto,
  CreateSprintDto,
  CreateSwimlaneDto,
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
  // apiUrl="" → "/api/v1" (same-origin via the container's nginx proxy); full URL in dev.
  baseUrl: `${config.apiUrl}/api/v1`,
  prepareHeaders: async (headers) => {
    const token = await getAccessToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    return headers;
  },
});

// Wrap so an expired/invalid token (401) drops the session and bounces back to the login form.
const baseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = async (args, apiCtx, extra) => {
  const result = await rawBaseQuery(args, apiCtx, extra);
  if (result.error && result.error.status === 401) {
    clearSession();
  }
  return result;
};

export const api = createApi({
  reducerPath: "api",
  baseQuery,
  tagTypes: ["Projects", "Boards", "Columns", "Swimlanes", "Cards", "Sprints", "Comments", "Members", "Users", "Me", "Links", "LinkTypes", "Poker", "Workflow"],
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
    updateProject: build.mutation<ProjectDto, { id: number; body: UpdateProjectDto }>({
      query: ({ id, body }) => ({ url: `projects/${id}`, method: "PUT", body }),
      invalidatesTags: ["Projects", "LinkTypes"],
    }),
    deleteProject: build.mutation<void, number>({
      query: (id) => ({ url: `projects/${id}`, method: "DELETE" }),
      invalidatesTags: ["Projects"],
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
    createBoard: build.mutation<BoardDto, CreateBoardDto>({
      query: (body) => ({ url: "boards", method: "POST", body }),
      invalidatesTags: ["Boards"],
    }),
    deleteBoard: build.mutation<void, number>({
      query: (id) => ({ url: `boards/${id}`, method: "DELETE" }),
      invalidatesTags: ["Boards"],
    }),

    // ---- Columns ----
    getColumns: build.query<BoardColumnDto[], number>({
      query: (boardId) => `columns?boardId=${boardId}`,
      providesTags: ["Columns"],
    }),
    createColumn: build.mutation<BoardColumnDto, CreateBoardColumnDto>({
      query: (body) => ({ url: "columns", method: "POST", body }),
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
    getCardsByBoard: build.query<CardDto[], number>({
      query: (boardId) => `cards?boardId=${boardId}`,
      providesTags: ["Cards"],
    }),
    getBacklog: build.query<CardDto[], number>({
      query: (projectId) => `cards?backlogProjectId=${projectId}`,
      providesTags: ["Cards"],
    }),
    getCardsBySprint: build.query<CardDto[], number>({
      query: (sprintId) => `cards?sprintId=${sprintId}`,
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
    // Typeahead: filtered and capped server-side so dropdowns never pull every card.
    searchCards: build.query<CardDto[], { projectId: number; search: string; type?: CardType; limit?: number }>({
      query: ({ projectId, search, type, limit }) =>
        `cards?projectId=${projectId}&search=${encodeURIComponent(search)}${type != null ? `&type=${type}` : ""}&limit=${limit ?? 20}`,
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
      invalidatesTags: ["Cards"],
    }),
    // Assignee-lane drag: changes only the assignee; every other field is preserved.
    assignCardUser: build.mutation<CardDto, { id: number; userId: string | null }>({
      query: ({ id, userId }) => ({ url: `cards/${id}/assignee`, method: "PUT", body: { userId } }),
      invalidatesTags: ["Cards"],
    }),
    // Epic-board drag: changes only the epic membership; every other field is preserved.
    assignCardEpic: build.mutation<CardDto, { id: number; epicId: number | null }>({
      query: ({ id, epicId }) => ({ url: `cards/${id}/epic`, method: "PUT", body: { epicId } }),
      invalidatesTags: ["Cards"],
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

    // ---- Planning poker ----
    getPokerState: build.query<PokerStateDto, number>({
      query: (cardId) => `cards/${cardId}/votes`,
      providesTags: ["Poker"],
    }),
    castPokerVote: build.mutation<void, { cardId: number; points: number }>({
      query: ({ cardId, points }) => ({ url: `cards/${cardId}/votes`, method: "PUT", body: { points } }),
      invalidatesTags: ["Poker"],
    }),
    revealPokerVotes: build.mutation<void, number>({
      query: (cardId) => ({ url: `cards/${cardId}/votes/reveal`, method: "POST" }),
      invalidatesTags: ["Poker"],
    }),
    clearPokerVotes: build.mutation<void, number>({
      query: (cardId) => ({ url: `cards/${cardId}/votes`, method: "DELETE" }),
      invalidatesTags: ["Poker"],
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
    getCard: build.query<CardDto, number>({
      query: (id) => `cards/${id}`,
      providesTags: ["Cards"],
    }),
    createCard: build.mutation<CardDto, CreateCardDto>({
      query: (body) => ({ url: "cards", method: "POST", body }),
      invalidatesTags: ["Cards"],
    }),
    updateCard: build.mutation<CardDto, { id: number; body: UpdateCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}`, method: "PUT", body }),
      invalidatesTags: ["Cards"],
    }),
    moveCard: build.mutation<CardDto, { id: number; body: MoveCardDto }>({
      query: ({ id, body }) => ({ url: `cards/${id}/move`, method: "PUT", body }),
      invalidatesTags: ["Cards"],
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
      invalidatesTags: ["Cards"],
    }),

    // ---- Sprints ----
    getSprints: build.query<SprintDto[], number>({
      query: (projectId) => `sprints?projectId=${projectId}`,
      providesTags: ["Sprints"],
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
  useGetProjectsQuery,
  useGetProjectQuery,
  useCreateProjectMutation,
  useUpdateProjectMutation,
  useDeleteProjectMutation,
  useGetBoardsByProjectQuery,
  useGetBoardQuery,
  useCreateBoardMutation,
  useDeleteBoardMutation,
  useGetColumnsQuery,
  useCreateColumnMutation,
  useDeleteColumnMutation,
  useGetSwimlanesQuery,
  useCreateSwimlaneMutation,
  useDeleteSwimlaneMutation,
  useGetCardsByBoardQuery,
  useGetBacklogQuery,
  useGetCardsBySprintQuery,
  useGetMyCardsQuery,
  useGetProjectCardsQuery,
  useSearchCardsQuery,
  useLazyGetCardQuery,
  useAssignCardEpicMutation,
  useAssignCardUserMutation,
  useScheduleCardMutation,
  useFlagCardMutation,
  useGetCardLinksQuery,
  useAddCardLinkMutation,
  useDeleteCardLinkMutation,
  useGetLinkTypesQuery,
  useAddLinkTypeMutation,
  useDeleteLinkTypeMutation,
  useGetPokerStateQuery,
  useCastPokerVoteMutation,
  useRevealPokerVotesMutation,
  useClearPokerVotesMutation,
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
  useCreateSprintMutation,
  useUpdateSprintMutation,
  useActivateSprintMutation,
  useCompleteSprintMutation,
  useGetCommentsQuery,
  useAddCommentMutation,
  useGetMembersQuery,
  useAddMemberMutation,
  useUpdateMemberRoleMutation,
  useRemoveMemberMutation,
  useGetUsersQuery,
  useGetMeQuery,
  useUpdateMeMutation,
} = api;
