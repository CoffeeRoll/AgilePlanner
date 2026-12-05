/**
 * The API slice and every hook, re-exported from the modules under `store/endpoints/`.
 *
 * This was a single 1,010-line `createApi` call (Specs/CodeQualityReview.md D4) - one of the two
 * files a plugin author reads, and a list of 128 endpoints nobody reads top to bottom.
 *
 * The split uses RTK Query's own `injectEndpoints`, so there is still exactly one slice and one
 * cache: `apiBase.ts` creates it, each module injects into it, and this file re-exports the
 * result. That matters for plugins, which call `api.enhanceEndpoints({ addTagTypes })` on the live
 * slice at import time - there is still only one slice for them to enhance.
 *
 * It stays as a barrel because around 60 files import hooks from `../store/api`. Importing from
 * `./endpoints/cards` directly works and is clearer in new code; importing from here stays correct.
 */

export { api } from "./apiBase";

export * from "./endpoints/admin";
export * from "./endpoints/banners";
export * from "./endpoints/boards";
export * from "./endpoints/cards";
export * from "./endpoints/dependencies";
export * from "./endpoints/partnerApps";
export * from "./endpoints/planningLayouts";
export * from "./endpoints/plugins";
export * from "./endpoints/programs";
export * from "./endpoints/projects";
export * from "./endpoints/requirements";
export * from "./endpoints/resources";
export * from "./endpoints/search";
export * from "./endpoints/sprints";
export * from "./endpoints/testing";
export * from "./endpoints/transfer";
export * from "./endpoints/users";
export * from "./endpoints/workflow";
