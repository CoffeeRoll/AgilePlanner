/**
 * Programs.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { ProgramReportDto, ProgramTimelineDto, ProjectDto } from "../../types";

export const programsApi = api.injectEndpoints({
  endpoints: (build) => ({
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

  }),
});

export const {
  useGetProgramTimelineQuery,
  useGetProgramChildrenQuery,
  useGetProgramReportQuery,
  useAttachProgramChildMutation,
  useDetachProgramChildMutation,
} = programsApi;
