/**
 * Plugin installation and settings.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { AvailablePluginsDto, PluginSettingsDto, PluginStateDto } from "../../types";

export const pluginsApi = api.injectEndpoints({
  endpoints: (build) => ({
    // ---- Installing plugins (Specs/PluginInstallation.md) --------------------------------
    // What the configured catalogs offer, merged with what is installed. One query rather than
    // two, because every interesting state is a relation between them.
    getAvailablePlugins: build.query<AvailablePluginsDto, void>({
      query: () => "system/plugins/available",
      providesTags: ["AvailablePlugins"],
    }),
    installPlugin: build.mutation<
      { installed: boolean; version?: string; message: string; restartRequired?: boolean },
      { packageId: string; version?: string }
    >({
      query: (body) => ({ url: "system/plugins/install", method: "POST", body }),
      // The frontend half is live immediately (the manifest endpoint reads the directory per
      // request), so the plugin list and the providers change without a restart. The backend
      // half does not - which is what the response says and the banner keeps saying.
      invalidatesTags: ["AvailablePlugins", "SystemPlugins", "Providers", "Resources"],
    }),

    uninstallPlugin: build.mutation<{ removed: boolean; message: string }, { packageId: string }>({
      query: ({ packageId }) => ({
        url: `system/plugins/${encodeURIComponent(packageId)}`,
        method: "DELETE",
      }),
      // The frontend half disappears at once, so the providers and the plugin list change now
      // even though the server half runs until the restart.
      invalidatesTags: ["AvailablePlugins", "SystemPlugins", "Providers", "Resources"],
    }),
    restartApi: build.mutation<{ restarting: boolean; message: string }, void>({
      query: () => ({ url: "system/plugins/restart", method: "POST" }),
    }),

    // Adding a catalog decides which publishers this server offers code from. A system-admin
    // action, but not a new power - installing a plugin is already arbitrary code execution here.
    addPluginCatalog: build.mutation<AvailablePluginsDto, { url: string }>({
      query: (body) => ({ url: "system/plugins/catalogs", method: "POST", body }),
      invalidatesTags: ["AvailablePlugins"],
    }),
    removePluginCatalog: build.mutation<AvailablePluginsDto, { url: string }>({
      query: ({ url }) => ({
        url: `system/plugins/catalogs?url=${encodeURIComponent(url)}`,
        method: "DELETE",
      }),
      invalidatesTags: ["AvailablePlugins"],
    }),

    // ---- Plugin settings (Specs/FrontendPlugins.md) --------------------------------------
    // Named ...SettingValues, not ...Settings: setProjectPluginSettings above already exists
    // and means something else entirely (which capabilities a project withholds from a
    // plugin). Two endpoints one letter apart, doing unrelated things, is worse than verbose.
    //
    // One pair of hooks per scope rather than one with a nullable projectId: the two have
    // different permissions and different cache lifetimes, and merging them would mean a
    // project admin's write invalidating every other project's cache.
    getSystemPluginSettingValues: build.query<PluginSettingsDto, string>({
      query: (name) => `system/plugins/${encodeURIComponent(name)}/settings`,
      providesTags: (_r, _e, name) => [{ type: "PluginSettings" as const, id: `system:${name}` }],
    }),
    setSystemPluginSettingValues: build.mutation<
      PluginSettingsDto, { name: string; values: Record<string, string | null> }
    >({
      query: ({ name, values }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/settings`,
        method: "PUT",
        body: { values },
      }),
      // Providers read these per request, so a saved value changes how references resolve.
      invalidatesTags: (_r, _e, { name }) =>
        [{ type: "PluginSettings" as const, id: `system:${name}` }, "Providers", "Resources"],
    }),
    resetSystemPluginSettingValue: build.mutation<PluginSettingsDto, { name: string; key: string }>({
      query: ({ name, key }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/settings/${encodeURIComponent(key)}`,
        method: "DELETE",
      }),
      invalidatesTags: (_r, _e, { name }) =>
        [{ type: "PluginSettings" as const, id: `system:${name}` }, "Providers", "Resources"],
    }),
    getProjectPluginSettingValues: build.query<
      PluginSettingsDto, { projectId: number; name: string }
    >({
      query: ({ projectId, name }) =>
        `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings`,
      providesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }],
    }),
    setProjectPluginSettingValues: build.mutation<
      PluginSettingsDto, { projectId: number; name: string; values: Record<string, string | null> }
    >({
      query: ({ projectId, name, values }) => ({
        url: `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings`,
        method: "PUT",
        body: { values },
      }),
      invalidatesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }, "Providers", "Resources"],
    }),
    resetProjectPluginSettingValue: build.mutation<
      PluginSettingsDto, { projectId: number; name: string; key: string }
    >({
      query: ({ projectId, name, key }) => ({
        url: `projects/${projectId}/plugins/${encodeURIComponent(name)}/settings/${encodeURIComponent(key)}`,
        method: "DELETE",
      }),
      invalidatesTags: (_r, _e, { projectId, name }) =>
        [{ type: "PluginSettings" as const, id: `project:${projectId}:${name}` }, "Providers", "Resources"],
    }),

    // Approve what a plugin may do with core data. Recorded against its CURRENT request, so a
    // plugin that later asks for more needs approving again.
    setPluginGrants: build.mutation<PluginStateDto, { name: string; capabilities: string[] }>({
      query: ({ name, capabilities }) => ({
        url: `system/plugins/${encodeURIComponent(name)}/grants`,
        method: "PUT",
        body: { capabilities },
      }),
      invalidatesTags: ["SystemPlugins", "ProjectPlugins"],
    }),

  }),
});

export const {
  useGetAvailablePluginsQuery,
  useInstallPluginMutation,
  useUninstallPluginMutation,
  useRestartApiMutation,
  useAddPluginCatalogMutation,
  useRemovePluginCatalogMutation,
  useGetSystemPluginSettingValuesQuery,
  useSetSystemPluginSettingValuesMutation,
  useResetSystemPluginSettingValueMutation,
  useGetProjectPluginSettingValuesQuery,
  useSetProjectPluginSettingValuesMutation,
  useResetProjectPluginSettingValueMutation,
  useSetPluginGrantsMutation,
} = pluginsApi;
