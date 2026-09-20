/**
 * Test plans, step sets and runs.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { CreateTestPlanDto, CreateTestStepTemplateDto, SaveTestPlanStepDto, TestPlanDto, TestPlanStepDto, TestRunDto, TestRunStepDto, TestStepTemplateDto, UpdateTestPlanDto, UpdateTestRunDto, UpdateTestRunStepDto, UpdateTestStepTemplateDto } from "../../types";

export const testingApi = api.injectEndpoints({
  endpoints: (build) => ({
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

  }),
});

export const {
  useGetTestPlansQuery,
  useGetTestPlanQuery,
  useCreateTestPlanMutation,
  useUpdateTestPlanMutation,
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
  useDeleteTestPlanMutation,
} = testingApi;
