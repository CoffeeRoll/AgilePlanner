/**
 * Import and export (Specs/ImportExport.md).
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { ImportDecisionsDto, ImportPreviewDto, ImportResultDto, TaskExportCountDto } from "../../types";

export const transferApi = api.injectEndpoints({
  endpoints: (build) => ({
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

  }),
});

export const {
  useGetTaskExportCountQuery,
  usePreviewTaskImportMutation,
  useImportTasksMutation,
} = transferApi;
