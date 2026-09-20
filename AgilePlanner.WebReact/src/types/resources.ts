/**
 * The reference graph: external things a work item can cite, and the providers that resolve them.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

/** A node of the reference graph: any addressable resource, internal or external. */
export interface ResourceRefDto {
  id: number;
  projectId: number;
  /** Provider plugin key: "card" | "gitea" | "wikijs" | "link" | future plugins. */
  provider: string;
  /** Provider-defined kind: "card" | "pull-request" | "issue" | "commit" | "repository" | "page" | "link". */
  kind: string;
  uri: string;
  url?: string | null;
  externalId?: string | null;
  title: string;
  status?: string | null;
  metadataJson?: string | null;
  lastSyncedAt?: string | null;
}

/** A graph edge from the queried entity's perspective. */
export interface ResourceLinkDto {
  id: number;
  relation: string;
  direction: "outgoing" | "incoming";
  resource: ResourceRefDto;
}

export interface AttachResourceDto {
  input: string;
  relation?: string | null;
}

export interface ResourceProviderDto {
  key: string;
  displayName: string;
  kinds: string[];
  inputHint: string;
  /** Browser-facing base URL of the provider's backing service (e.g. the Wiki.js site),
   * for provider-specific UI actions like "Edit on Wiki.js". */
  publicBaseUrl?: string | null;
}

/** A reference-search hit: previewable resource + the exact input string that attaches it. */
export interface ResourceSearchResultDto {
  input: string;
  resource: ResourceRefDto;
}

/** A resource's renderable body, served live by its provider plugin. */
export interface ResourceContentDto {
  format: string;
  body: string;
  title?: string | null;
  updatedAt?: string | null;
}

/** View/edit links for an entity's wiki page. */
export interface WikiPageLinkDto {
  url: string;
  editUrl: string;
}

/** Entities that own a references panel (route segment of the resources API). */
export type ResourceSubjectType = "cards" | "requirements" | "pipelines" | "testplans";

/** A repository from a source-control provider plugin (e.g. Gitea). */
export interface RepositoryDto {
  provider: string;
  fullName: string;
  defaultBranch?: string | null;
  htmlUrl?: string | null;
  /** URL a CI agent would clone (used by the pipeline clone step). */
  cloneUrl?: string | null;
}

export interface CreatedBranchDto {
  name: string;
  url?: string | null;
}
