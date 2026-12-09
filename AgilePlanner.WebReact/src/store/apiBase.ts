import { createApi, fetchBaseQuery, type BaseQueryFn } from "@reduxjs/toolkit/query/react";
import type { FetchArgs, FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { clearSession, forceRefresh, getAccessToken } from "../auth";
import { config } from "../config";
import { isRateLimited, sendPastRateLimit } from "../rateLimit";

const rawBaseQuery = fetchBaseQuery({
  // apiUrl="" -> "/api/v1" (same-origin via the container's nginx proxy); full URL in dev.
  baseUrl: `${config.apiUrl}/api/v1`,
  prepareHeaders: async (headers) => {
    const token = await getAccessToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    return headers;
  },
});

// A request the rate limiter refused is sent again once it has room, which is usually a second
// later: the limiter refuses before anything runs, so a save is as safe to send again as a read
// (rateLimit.ts). A plugin's own 429 is not the limiter's and is never sent again.
const limitedBaseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = (args, apiCtx, extra) =>
  sendPastRateLimit(
    async () => rawBaseQuery(args, apiCtx, extra),
    async (result) =>
      result.error && isRateLimited(result.error.status, result.error.data)
        ? { retryAfter: result.meta?.response?.headers.get("Retry-After") ?? null }
        : null,
    apiCtx.signal,
  );

// A 401 usually just means the access token lapsed mid-request (or was rejected for clock skew).
// Force one refresh and retry before giving up: only a SECOND 401 - i.e. the refresh itself
// couldn't produce a usable token - drops the session and bounces back to the login form. This
// keeps a single expired request from logging the user out.
const baseQuery: BaseQueryFn<string | FetchArgs, unknown, FetchBaseQueryError> = async (args, apiCtx, extra) => {
  let result = await limitedBaseQuery(args, apiCtx, extra);
  if (result.error && result.error.status === 401) {
    if (await forceRefresh()) {
      result = await limitedBaseQuery(args, apiCtx, extra);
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
  // creating a second one. Plugin tags are never listed here, or core would name plugins' nouns
  // so they could invalidate their own caches (Specs/CodeQualityReview.md B2).
  tagTypes: ["Projects", "Boards", "Columns", "Swimlanes", "Cards", "Sprints", "Comments", "Checklist", "Members", "Users", "Me", "Links", "LinkTypes", "Workflow", "Resources", "Requirements", "TestPlans", "TestRuns", "TestStepTemplates", "Providers", "SystemPlugins", "ProjectPlugins", "PluginSettings", "AvailablePlugins", "Programs", "SystemUsers", "CardTypes", "SystemHealth", "Banners", "PartnerApps", "Preferences", "PlanningLayouts"],
  endpoints: () => ({}),
});
