/**
 * Boards, columns and swimlanes.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { BoardColumnDto, BoardDto, CreateBoardColumnDto, CreateSwimlaneDto, SwimlaneDto, UpdateBoardColumnDto } from "../../types";

export const boardsApi = api.injectEndpoints({
  endpoints: (build) => ({
    // ---- Boards ----
    getBoardsByProject: build.query<BoardDto[], number>({
      query: (projectId) => `boards?projectId=${projectId}`,
      providesTags: ["Boards"],
    }),
    getBoard: build.query<BoardDto, number>({
      query: (id) => `boards/${id}`,
      providesTags: ["Boards"],
    }),
    // A sprint's own board (its own columns), auto-provisioned on first view.
    getSprintBoard: build.query<BoardDto, number>({
      query: (sprintId) => `boards/for-sprint/${sprintId}`,
      providesTags: ["Boards"],
    }),
    // (Boards are created/removed server-side: the default project board at project
    // creation and each sprint's board on first view - the client never does either.)

    // ---- Columns ----
    getColumns: build.query<BoardColumnDto[], number>({
      query: (boardId) => `columns?boardId=${boardId}`,
      providesTags: ["Columns"],
    }),
    createColumn: build.mutation<BoardColumnDto, CreateBoardColumnDto>({
      query: (body) => ({ url: "columns", method: "POST", body }),
      invalidatesTags: ["Columns"],
    }),
    updateColumn: build.mutation<BoardColumnDto, { id: number; body: UpdateBoardColumnDto }>({
      query: ({ id, body }) => ({ url: `columns/${id}`, method: "PUT", body }),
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

  }),
});

export const {
  useGetBoardsByProjectQuery,
  useGetBoardQuery,
  useGetSprintBoardQuery,
  useGetColumnsQuery,
  useCreateColumnMutation,
  useUpdateColumnMutation,
  useDeleteColumnMutation,
  useGetSwimlanesQuery,
  useCreateSwimlaneMutation,
  useDeleteSwimlaneMutation,
} = boardsApi;
