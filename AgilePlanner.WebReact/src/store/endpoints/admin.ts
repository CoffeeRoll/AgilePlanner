/**
 * System administration.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type {
  PluginStateDto,
  SetUserPermissionsDto,
  SystemHealthDto,
  UpdateProfileDto,
  UserDto,
} from "../../types";

export const adminApi = api.injectEndpoints({
  endpoints: (build) => ({
    // ---- System administration (realm-admin only) ----
    getSystemPlugins: build.query<PluginStateDto[], void>({
      query: () => "system/plugins",
      providesTags: ["SystemPlugins"],
    }),
    setPluginEnabled: build.mutation<PluginStateDto, { name: string; enabled: boolean }>({
      query: ({ name, enabled }) => ({
        url: `system/plugins/${encodeURIComponent(name)}`,
        method: "PUT",
        body: { enabled },
      }),
      // Toggling changes which providers exist and how references resolve/search.
      invalidatesTags: ["SystemPlugins", "Providers", "Resources"],
    }),
    // ---- System health (Specs/Telemetry.md) ----
    // ONE query for the whole tab. The panels are read together, the expensive part is reaching
    // the metrics store at all, and a page that fires eight requests takes eight timeouts to
    // report that the store is down.
    getSystemHealth: build.query<SystemHealthDto, void>({
      query: () => "system/health",
      providesTags: ["SystemHealth"],
    }),
    setSystemHealthEnabled: build.mutation<SystemHealthDto, boolean>({
      query: (enabled) => ({ url: "system/health", method: "PUT", body: { enabled } }),
      invalidatesTags: ["SystemHealth"],
    }),

    // ---- System users (creator permissions) ----
    getSystemUsers: build.query<UserDto[], void>({
      query: () => "system/users",
      providesTags: ["SystemUsers"],
    }),
    setUserPermissions: build.mutation<UserDto, { id: string; body: SetUserPermissionsDto }>({
      query: ({ id, body }) => ({ url: `system/users/${id}/permissions`, method: "PUT", body }),
      invalidatesTags: ["SystemUsers"],
    }),

    getUsers: build.query<UserDto[], string | void>({
      query: (search) => `users?search=${encodeURIComponent(search ?? "")}&limit=20`,
      providesTags: ["Users"],
    }),
    getMe: build.query<UserDto, void>({
      query: () => "users/me",
      providesTags: ["Me"],
    }),
    updateMe: build.mutation<UserDto, UpdateProfileDto>({
      query: (body) => ({ url: "users/me", method: "PUT", body }),
      invalidatesTags: ["Me", "Members", "Cards"],
    }),
  }),
});

export const {
  useGetSystemPluginsQuery,
  useSetPluginEnabledMutation,
  useGetSystemHealthQuery,
  useSetSystemHealthEnabledMutation,
  useGetSystemUsersQuery,
  useSetUserPermissionsMutation,
  useGetUsersQuery,
  useGetMeQuery,
  useUpdateMeMutation,
} = adminApi;
