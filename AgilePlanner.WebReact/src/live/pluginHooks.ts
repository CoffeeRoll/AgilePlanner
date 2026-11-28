import { useEffect, useRef } from "react";
import { useLiveNotices } from "./liveContext";
import { RESYNC, type LiveNotice } from "./notices";

/**
 * For a plugin's page: calls `handler` when the plugin's own notices for `topic` arrive from the
 * project being viewed (Specs/SSE.md).
 *
 * `plugin` is the plugin's name as its backend declares it (`IAgilePlannerPlugin.Name`), which the
 * host puts on every notice the plugin sends through `ILiveNotices`.
 *
 * `handler` is also called with null whenever the stream (re)opens or the server dropped notices
 * for this reader: anything may have changed meanwhile, so the page reloads what it shows.
 */
export function useLiveNotice(plugin: string, topic: string, handler: (notice: LiveNotice | null) => void): void {
  const live = useLiveNotices();
  const latest = useRef(handler);
  useEffect(() => {
    latest.current = handler;
  });
  const subscribe = live?.subscribe;
  useEffect(() => {
    if (!subscribe) return;
    return subscribe((notices) => {
      if (notices.some((n) => n.kind === RESYNC.kind)) {
        latest.current(null);
        return;
      }
      for (const notice of notices) {
        if (notice.kind === "plugin" && notice.plugin === plugin && notice.topic === topic) latest.current(notice);
      }
    });
  }, [subscribe, plugin, topic]);
}

/**
 * Whether the project's live stream is open and heard from. A plugin that polls keeps polling
 * while this is false: the stream may be blocked by a proxy, or the server may be restarting.
 */
export function useLiveStatus(): boolean {
  return useLiveNotices()?.live ?? false;
}
