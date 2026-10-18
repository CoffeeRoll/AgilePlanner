/**
 * Import and export (Specs/ImportExport.md).
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

import type { MessageDto } from "./messages";

/** What an export scope holds, and whether an import would accept that many. */
export interface TaskExportCountDto {
  count: number;
  limit: number;
  withinLimit: boolean;
}

/** The export dialog's choices. Minimal mode carries type, title and description only; the
 * include flags refine full mode, except links which apply to both. */
export interface TaskExportOptions {
  mode: "full" | "minimal";
  comments: boolean;
  links: boolean;
  pluginData: boolean;
  resources: boolean;
}

/** What an import needs from a person. Empty means the safe answer everywhere: drop plugin
 * data for absent plugins, leave unresolved sprints unassigned, create rather than overwrite. */
export interface ImportDecisionsDto {
  keepPluginData: string[];
  createSprints: string[];
  /** Item ref in the file -> the id of the existing card it replaces. */
  replace: Record<string, number>;
}

export interface ImportSprintPlanDto {
  name: string;
  existsHere: boolean;
  /** "join" | "create" | "unassigned". */
  action: string;
  addedPoints: number;
  currentPoints?: number | null;
  itemCount: number;
}

export interface ImportContainerPlanDto {
  ref: string;
  title: string;
  existsHere: boolean;
  existingCardId?: number | null;
  /** "join" | "create". */
  action: string;
  addedItemCount: number;
}

/** An incoming item matching something already here - by ref (an identity) or by title (a
 * coincidence). */
export interface ImportMatchDto {
  ref: string;
  title: string;
  existingCardId: number;
  existingRef: string;
  action: string;
}

export interface ImportPluginPlanDto {
  key: string;
  name: string;
  version?: string | null;
  installed: boolean;
  /** "import" | "drop" | "keep". */
  action: string;
  itemCount: number;
}

/** One degradation, aggregated by cause rather than repeated per item. */
export interface ImportNoticeDto {
  kind: string;
  message: string;
  /** The same, coded, which is what the client shows (apiMessageText). */
  messageCoded: MessageDto;
  count: number;
}

/** What an import would do. Nothing has been written when this arrives. */
export interface ImportPreviewDto {
  exportedFrom?: { projectKey: string; projectName: string } | null;
  exportedAt?: string | null;
  mode: string;
  fromThisProject: boolean;
  itemCount: number;
  commentCount: number;
  linkCount: number;
  itemLimit: number;
  /** Non-empty means the file cannot be imported at all. */
  blockers: string[];
  /** The same, coded, which is what the client shows (apiMessageText). */
  blockersCoded: MessageDto[];
  createCount: number;
  replaceCount: number;
  joinCount: number;
  firstNewRef?: string | null;
  lastNewRef?: string | null;
  sprints: ImportSprintPlanDto[];
  containers: ImportContainerPlanDto[];
  sameItems: ImportMatchDto[];
  titleMatches: ImportMatchDto[];
  plugins: ImportPluginPlanDto[];
  attention: ImportNoticeDto[];
}

export interface ImportResultDto {
  created: number;
  replaced: number;
  joined: number;
  firstRef?: string | null;
  lastRef?: string | null;
  cardIds: number[];
  notices: ImportNoticeDto[];
}
