import { createApi, fetchBaseQuery, type BaseQueryFn } from "@reduxjs/toolkit/query/react";
import type { FetchArgs, FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { clearSession, forceRefresh, getAccessToken } from "../auth";
import { config } from "../config";

const rawBaseQuery = fetchBaseQuery({
  // apiUrl="" -> "/api/v1" (same-origin via the container's nginx proxy); full URL in dev.
  baseUrl: `${config.apiUrl}/api/v1`,
  prepareHeaders: async (headers) => {
    const token = await getAccessToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    return headers;
  },
});

// A 401 usually just means the access token lapsed mid-request (or was rejected for clock skew).
// Force one refresh and retry before giving up: only a SECOND 401 - i.e. the refresh itself
// couldn't produce a usable token - drops the session and bounces back to the login form. This
// keeps a single expired request from logging the user out.
const baseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = async (args, apiCtx, extra) => {
  let result = await rawBaseQuery(args, apiCtx, extra);
  if (result.error && result.error.status === 401) {
    if (await forceRefresh()) {
      result = await rawBaseQuery(args, apiCtx, extra);
    }
    if (result.error && result.error.status === 401) {
      clearSession();
    }
  }
  return result;
};

export const api = createApi({
  reducerPath: "api",
  baseQuery,
  // Core's own cache vocabulary, and only core's.
  //
  // A plugin registers its tags on this slice at import time with
  // `api.enhanceEndpoints({ addTagTypes: [...] })`, which pushes into the list below rather than
  // creating a second one. "Poker", "Pipelines" and "StageTemplates" used to be here, which meant
  // core named three plugins' nouns so those plugins could invalidate their own caches
  // (Specs/CodeQualityReview.md B2).
  tagTypes: ["Projects", "Boards", "Columns", "Swimlanes", "Cards", "Sprints", "Comments", "Members", "Users", "Me", "Links", "LinkTypes", "Workflow", "Resources", "Requirements", "TestPlans", "TestRuns", "TestStepTemplates", "Providers", "SystemPlugins", "ProjectPlugins", "PluginSettings", "AvailablePlugins", "Programs", "SystemUsers", "CardTypes", "SystemHealth", "Banners", "PartnerApps", "Preferences"],
  endpoints: () => ({}),
});
