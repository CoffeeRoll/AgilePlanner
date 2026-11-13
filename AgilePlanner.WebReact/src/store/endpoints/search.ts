/**
 * Advanced search (Specs/AdvancedSearch.md): running a search, and what the query bar offers.
 *
 * Injected into the shared slice like every other module here; `store/api.ts` re-exports the hooks.
 */
import { api } from "../apiBase";
import type { CardSearchRequestDto, CardSearchResultDto, SearchFieldDto, SearchValueDto } from "../../types";

export const searchApi = api.injectEndpoints({
  endpoints: (build) => ({
    // A POST because a filter is a tree, but it reads nothing it changes, so it is a query: it
    // caches by its arguments and refetches when cards change.
    runCardSearch: build.query<CardSearchResultDto, CardSearchRequestDto>({
      query: (body) => ({ url: "cards/search", method: "POST", body }),
      providesTags: ["Cards"],
    }),
    // Plugin fields come and go as plugins are turned on and off, so the list is not kept past the
    // usual minute, and a system-wide switch refreshes it at once.
    getSearchFields: build.query<SearchFieldDto[], void>({
      query: () => "search/fields",
      providesTags: ["SystemPlugins"],
    }),
    getSearchValues: build.query<SearchValueDto[], { field: string; search: string }>({
      query: ({ field, search }) =>
        `search/values?field=${encodeURIComponent(field)}&search=${encodeURIComponent(search)}`,
      providesTags: ["Cards"],
    }),
  }),
});

export const { useRunCardSearchQuery, useGetSearchFieldsQuery, useGetSearchValuesQuery } = searchApi;
