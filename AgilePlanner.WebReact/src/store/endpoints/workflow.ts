/**
 * Workflow states and link types.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import { CardType } from "../../types";
import type { CreateLinkTypeDto, CreateWorkflowStateDto, LinkTypeDto, UpdateLinkTypeDto, WorkflowStateDto } from "../../types";

export const workflowApi = api.injectEndpoints({
  endpoints: (build) => ({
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
    // Whether a type sets an order changes which links the dependency graph checks, so the graph's
    // problems are refetched with it.
    updateLinkType: build.mutation<LinkTypeDto, { id: number } & UpdateLinkTypeDto>({
      query: ({ id, ...body }) => ({ url: `linktypes/${id}`, method: "PUT", body }),
      invalidatesTags: ["LinkTypes", "Links"],
    }),
    deleteLinkType: build.mutation<void, number>({
      query: (id) => ({ url: `linktypes/${id}`, method: "DELETE" }),
      invalidatesTags: ["LinkTypes", "Links"],
    }),
  }),
});

export const {
  useGetWorkflowQuery,
  useAddWorkflowStateMutation,
  useDeleteWorkflowStateMutation,
  useGetLinkTypesQuery,
  useAddLinkTypeMutation,
  useUpdateLinkTypeMutation,
  useDeleteLinkTypeMutation,
} = workflowApi;
