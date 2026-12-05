/**
 * Saved planning-page layouts (Specs/PlanningLayouts.md).
 */
import { api } from "../apiBase";
import type { PlanningLayoutDto, SavePlanningLayoutDto } from "../../types";

export const planningLayoutsApi = api.injectEndpoints({
  endpoints: (build) => ({
    // The caller's personal layouts, then the ones shared with the project.
    getPlanningLayouts: build.query<PlanningLayoutDto[], number>({
      query: (projectId) => `projects/${projectId}/planning-layouts`,
      providesTags: ["PlanningLayouts"],
    }),
    createPlanningLayout: build.mutation<PlanningLayoutDto, { projectId: number; body: SavePlanningLayoutDto }>({
      query: ({ projectId, body }) => ({ url: `projects/${projectId}/planning-layouts`, method: "POST", body }),
      invalidatesTags: ["PlanningLayouts"],
    }),
    updatePlanningLayout: build.mutation<PlanningLayoutDto, { id: number; body: SavePlanningLayoutDto }>({
      query: ({ id, body }) => ({ url: `planning-layouts/${id}`, method: "PUT", body }),
      invalidatesTags: ["PlanningLayouts"],
    }),
    sharePlanningLayout: build.mutation<PlanningLayoutDto, { id: number; projectId: number | null }>({
      query: ({ id, projectId }) => ({ url: `planning-layouts/${id}/share`, method: "PUT", body: { projectId } }),
      invalidatesTags: ["PlanningLayouts"],
    }),
    deletePlanningLayout: build.mutation<void, number>({
      query: (id) => ({ url: `planning-layouts/${id}`, method: "DELETE" }),
      invalidatesTags: ["PlanningLayouts"],
    }),
  }),
});

export const {
  useGetPlanningLayoutsQuery,
  useCreatePlanningLayoutMutation,
  useUpdatePlanningLayoutMutation,
  useSharePlanningLayoutMutation,
  useDeletePlanningLayoutMutation,
} = planningLayoutsApi;
