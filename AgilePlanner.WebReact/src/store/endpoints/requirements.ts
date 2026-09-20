/**
 * Requirements.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { CreateRequirementDto, RequirementDto, UpdateRequirementDto } from "../../types";

export const requirementsApi = api.injectEndpoints({
  endpoints: (build) => ({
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

  }),
});

export const {
  useGetRequirementsQuery,
  useGetRequirementQuery,
  useCreateRequirementMutation,
  useUpdateRequirementMutation,
  useDeleteRequirementMutation,
} = requirementsApi;
