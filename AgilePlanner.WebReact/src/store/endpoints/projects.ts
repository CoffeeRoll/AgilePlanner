/**
 * Projects.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { CardTypeDefinitionDto, CreateProjectDto, HierarchyLevelDto, ProjectDto, ProjectKeyCheckDto, ProjectPluginDto, UpdateProjectDto, UpsertCardTypeDto } from "../../types";

export const projectsApi = api.injectEndpoints({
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
    // The hierarchy's levels, application-wide; system admins change them.
    getCardLevels: build.query<HierarchyLevelDto[], void>({
      query: () => "card-levels",
      providesTags: ["CardTypes"],
    }),
    addCardLevel: build.mutation<HierarchyLevelDto, { name: string; pluralName?: string | null; rank?: number | null }>({
      query: (body) => ({ url: "card-levels", method: "POST", body }),
      invalidatesTags: ["CardTypes", "Cards"],
    }),
    renameCardLevel: build.mutation<HierarchyLevelDto, { id: number; name: string; pluralName: string }>({
      query: ({ id, name, pluralName }) => ({ url: `card-levels/${id}`, method: "PUT", body: { name, pluralName } }),
      invalidatesTags: ["CardTypes", "Cards"],
    }),
    deleteCardLevel: build.mutation<void, number>({
      query: (id) => ({ url: `card-levels/${id}`, method: "DELETE" }),
      invalidatesTags: ["CardTypes"],
    }),
    // The built-in types, which system admins edit.
    getBuiltInCardTypes: build.query<CardTypeDefinitionDto[], void>({
      query: () => "card-types",
      providesTags: ["CardTypes"],
    }),
    updateBuiltInCardType: build.mutation<CardTypeDefinitionDto, { typeId: number; body: UpsertCardTypeDto }>({
      query: ({ typeId, body }) => ({ url: `card-types/${typeId}`, method: "PUT", body }),
      invalidatesTags: ["CardTypes", "Cards"],
    }),
    // Hides a type from a project's pickers, or shows it again.
    setCardTypeHidden: build.mutation<void, { projectId: number; typeId: number; hidden: boolean }>({
      query: ({ projectId, typeId, hidden }) => ({
        url: `projects/${projectId}/card-types/${typeId}/hidden`,
        method: "PUT",
        body: { hidden },
      }),
      invalidatesTags: ["CardTypes"],
    }),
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

  }),
});

export const {
  useGetProjectsQuery,
  useGetProjectQuery,
  useCreateProjectMutation,
  useGetProjectKeyCheckQuery,
  useUpdateProjectMutation,
  useGetProjectPluginsQuery,
  useSetProjectPluginSettingsMutation,
  useGetCardLevelsQuery,
  useAddCardLevelMutation,
  useRenameCardLevelMutation,
  useDeleteCardLevelMutation,
  useGetBuiltInCardTypesQuery,
  useUpdateBuiltInCardTypeMutation,
  useSetCardTypeHiddenMutation,
  useGetCardTypesQuery,
  useCreateCardTypeMutation,
  useUpdateCardTypeMutation,
  useDeleteCardTypeMutation,
  useDeleteProjectMutation,
  useSetProjectFavoriteMutation,
} = projectsApi;
