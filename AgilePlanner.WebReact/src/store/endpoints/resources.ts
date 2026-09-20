/**
 * The reference graph, and source control providers.
 *
 * Injected into the shared slice rather than declared in one 1,010-line `createApi`
 * (Specs/CodeQualityReview.md D4). `store/api.ts` re-exports every hook, so call sites are
 * unchanged.
 */
import { api } from "../apiBase";
import type { AttachResourceDto, ResourceContentDto, ResourceLinkDto, ResourceProviderDto, ResourceRefDto, ResourceSearchResultDto, ResourceSubjectType } from "../../types";

export const resourcesApi = api.injectEndpoints({
  endpoints: (build) => ({
    // ---- Reference graph (resources) ----
    // Cards AND requirements reference anything a provider plugin resolves: Gitea PRs/issues,
    // Wiki.js pages, other work items, plain URLs. The subject is just a route segment, so
    // future entity types slot in without new endpoints. Providers are listed dynamically so
    // new backend plugins appear here with zero frontend changes.
    getResourceProviders: build.query<ResourceProviderDto[], number | undefined>({
      // With a projectId the server drops plugins that project turned off, so plugin UI
      // (chips, wiki tabs, search hints) hides per project.
      query: (projectId) => (projectId != null ? `resources/providers?projectId=${projectId}` : "resources/providers"),
      providesTags: ["Providers"],
    }),
    // Typeahead: confirm a reference exists (with live title/status) before attaching it.
    searchResources: build.query<ResourceSearchResultDto[], { projectId: number; q: string }>({
      query: ({ projectId, q }) => `resources/search?projectId=${projectId}&q=${encodeURIComponent(q)}`,
    }),
    // ---- Source control (IRepositoryProvider plugins, e.g. Gitea) ----
    getEntityResources: build.query<ResourceLinkDto[], { subject: ResourceSubjectType; id: number }>({
      query: ({ subject, id }) => `resources/${subject}/${id}`,
      providesTags: ["Resources"],
    }),
    attachEntityResource: build.mutation<
      ResourceLinkDto,
      { subject: ResourceSubjectType; id: number; body: AttachResourceDto }
    >({
      query: ({ subject, id, body }) => ({ url: `resources/${subject}/${id}`, method: "POST", body }),
      invalidatesTags: ["Resources"],
    }),
    detachResource: build.mutation<void, number>({
      query: (linkId) => ({ url: `resources/links/${linkId}`, method: "DELETE" }),
      invalidatesTags: ["Resources"],
    }),
    refreshResource: build.mutation<ResourceRefDto, number>({
      query: (refId) => ({ url: `resources/${refId}/refresh`, method: "POST" }),
      invalidatesTags: ["Resources"],
    }),
    // A resource's live body via its provider plugin (e.g. wiki page markdown).
    getResourceContent: build.query<ResourceContentDto, number>({
      query: (refId) => `resources/${refId}/content`,
      providesTags: ["Resources"],
    }),
    // Ensure + link the requirement's wiki page (seeded with its markdown, under the
    // project's root node); returns view/edit URLs. Served by the Wiki.js plugin's own
    // controller - the client supplies the document content it is already editing.

  }),
});

export const {
  useGetResourceProvidersQuery,
  useSearchResourcesQuery,
  useGetEntityResourcesQuery,
  useAttachEntityResourceMutation,
  useDetachResourceMutation,
  useRefreshResourceMutation,
  useGetResourceContentQuery,
} = resourcesApi;
