import { createContext, useContext } from "react";
import type { LiveNotice } from "./notices";

/** A page's view of its project's live stream (Specs/SSE.md). */
export interface LiveNotices {
  /** Whether the stream is open and heard from. When it is not, pages fall back to what they did before it existed. */
  live: boolean;
  /** Core changes held back while some part of the page holds reloads (see {@link LiveNotices.hold}). */
  pending: number;
  /**
   * Hears every batch of notices from other tabs, plugins' included, and a resync whenever the
   * stream (re)opens. Returns the way to stop.
   */
  subscribe(listener: (notices: LiveNotice[]) => void): () => void;
  /**
   * Holds core reloads back until released: for a page that must not change under the reader's
   * hand (a drag, an open menu), or whose reader turned live updates off. What arrives meanwhile
   * is counted in {@link LiveNotices.pending} and reloaded on the last release.
   */
  hold(): () => void;
  /** Reloads what is held now, holding or not. */
  reloadNow(): void;
}

export const LiveNoticesContext = createContext<LiveNotices | null>(null);

/** The project's live stream, or null outside a project page. */
export function useLiveNotices(): LiveNotices | null {
  return useContext(LiveNoticesContext);
}
