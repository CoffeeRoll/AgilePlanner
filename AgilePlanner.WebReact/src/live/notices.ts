/**
 * One thing that changed in a project, as the server's live stream names it (Specs/SSE.md). It
 * says what changed and nothing about what it became: a page that hears of it reloads.
 */
export interface LiveNotice {
  /** "card", "sprint" or "plugin"; "resync" when the page should reload everything. */
  kind: string;
  /** The changed thing's id. Absent when several changed at once, as in an import. */
  id?: string;
  /** "created", "updated", "deleted", or a transition such as "completed". */
  action: string;
  /** For a plugin's notice, the plugin's key. */
  plugin?: string;
  /** For a plugin's notice, what of the plugin's changed. */
  topic?: string;
  /** The tab whose request caused the change. */
  origin?: string;
}

/**
 * Not sent by the server: what a page's listeners hear when the stream has just opened, or the
 * server dropped notices for this reader. Either way, whatever the page shows may be stale.
 */
export const RESYNC: LiveNotice = { kind: "resync", action: "resync" };

/** The core cache tags a notice can make stale. */
export type CoreTag = "Cards" | "Sprints";

/** Every core tag a project page might show, for a reload of everything. */
export const ALL_CORE_TAGS: CoreTag[] = ["Cards", "Sprints"];

/**
 * The core cache tags a batch of notices makes stale.
 *
 * A sprint's change reloads cards as well: completing one moves its unfinished cards to the
 * backlog, and starting one changes what the board shows. A plugin's notice reloads nothing of
 * core's; the plugin hears it and reloads its own.
 */
export function staleTags(notices: LiveNotice[]): CoreTag[] {
  const tags = new Set<CoreTag>();
  for (const notice of notices) {
    if (notice.kind === "card") tags.add("Cards");
    else if (notice.kind === "sprint") {
      tags.add("Sprints");
      tags.add("Cards");
    } else if (notice.kind === RESYNC.kind) ALL_CORE_TAGS.forEach((tag) => tags.add(tag));
  }
  return ALL_CORE_TAGS.filter((tag) => tags.has(tag));
}

/** How many of a batch's notices are about core's own data, for a "N changes" count. */
export function coreChanges(notices: LiveNotice[]): number {
  return notices.filter((n) => n.kind === "card" || n.kind === "sprint" || n.kind === RESYNC.kind).length;
}
