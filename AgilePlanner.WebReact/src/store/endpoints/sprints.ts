/**
 * Sprints.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { CreateSprintDto, SprintDto, UpdateSprintDto } from "../../types";

export const sprintsApi = api.injectEndpoints({
  endpoints: (build) => ({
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
    // Several sprints in one project, all created or none (Specs/SprintAndContainerPages.md).
    createSprints: build.mutation<SprintDto[], CreateSprintDto[]>({
      query: (body) => ({ url: "sprints/batch", method: "POST", body }),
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

  }),
});

export const {
  useGetSprintsQuery,
  useGetSprintQuery,
  useCreateSprintMutation,
  useCreateSprintsMutation,
  useUpdateSprintMutation,
  useActivateSprintMutation,
  useCompleteSprintMutation,
} = sprintsApi;
