/**
 * People: members, profiles and the user directory.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import { ProjectRole } from "../../types";
import type {
  AddProjectMemberDto,
  ProjectMemberDto,
  UpdateUserPreferencesDto,
  UserPreferencesDto,
} from "../../types";

export const usersApi = api.injectEndpoints({
  endpoints: (build) => ({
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

    // ---- The signed-in user's own preferences (Specs/Internationalization.md 5.1) ----
    // LocaleGate reads this before the app renders, and the language picker writes it.
    getMyPreferences: build.query<UserPreferencesDto, void>({
      query: () => "users/me/preferences",
      providesTags: ["Preferences"],
    }),
    updateMyPreferences: build.mutation<UserPreferencesDto, UpdateUserPreferencesDto>({
      query: (body) => ({ url: "users/me/preferences", method: "PUT", body }),
      invalidatesTags: ["Preferences"],
    }),

    // ---- Users ----
    // Typeahead: filtered and capped server-side so dropdowns never pull the whole user table.
  }),
});

export const {
  useGetMembersQuery,
  useAddMemberMutation,
  useUpdateMemberRoleMutation,
  useRemoveMemberMutation,
  useGetMyPreferencesQuery,
  useUpdateMyPreferencesMutation,
} = usersApi;
