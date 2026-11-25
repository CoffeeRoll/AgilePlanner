import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useDispatch } from "react-redux";
import { api } from "../store/api";
import { config } from "../config";
import { clientId } from "./clientId";
import { LiveConnection } from "./liveConnection";
import { LiveNoticesContext, type LiveNotices } from "./liveContext";
import { ALL_CORE_TAGS, RESYNC, coreChanges, staleTags, type CoreTag, type LiveNotice } from "./notices";

/** Notices are gathered this long, so a burst (an import, a sprint completing) is one reload. */
const GATHER_MS = 500;

/** A tab hidden this long lets go of its stream; showing it again reopens and reloads. */
const HIDDEN_GRACE_MS = 120_000;

/**
 * Keeps the project's live stream open while any of its pages is shown, and turns what it hears
 * into reloads (Specs/SSE.md).
 *
 * Core's own data is reloaded here, by cache tag, so a page needs nothing to stay current. A page
 * that must not change on its own (the board with live updates off, or mid-drag) holds reloads
 * back. Plugins subscribe and reload their own.
 *
 * When the stream is not live, a page is reloaded whenever the tab comes back into view instead,
 * so a board left open is at worst as stale as the last time the reader looked away.
 */
export default function LiveNoticesProvider({ projectId, children }: { projectId: number; children: ReactNode }) {
  const dispatch = useDispatch();
  const [live, setLive] = useState(false);
  const [pending, setPending] = useState(0);
  const liveNow = useRef(false);
  const listeners = useRef(new Set<(notices: LiveNotice[]) => void>());
  const holds = useRef(0);
  const held = useRef(new Set<CoreTag>());
  const gathered = useRef<LiveNotice[]>([]);
  const gatherTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  const invalidate = useCallback(
    (tags: CoreTag[]) => {
      if (tags.length > 0) dispatch(api.util.invalidateTags(tags));
    },
    [dispatch],
  );

  /** Reloads these tags now, or holds them if something is holding. */
  const reload = useCallback(
    (tags: CoreTag[], changes: number) => {
      if (tags.length === 0) return;
      if (holds.current > 0) {
        tags.forEach((tag) => held.current.add(tag));
        setPending((p) => p + changes);
        return;
      }
      invalidate(tags);
    },
    [invalidate],
  );

  /**
   * Reloads what the notices make stale and tells the listeners. `changes` is what a reader
   * holding reloads is told is waiting; a reload that is only a precaution counts none.
   */
  const deliver = useCallback(
    (notices: LiveNotice[], changes = coreChanges(notices)) => {
      reload(staleTags(notices), changes);
      listeners.current.forEach((listener) => listener(notices));
    },
    [reload],
  );

  useEffect(() => {
    if (!projectId) return;

    const flush = () => {
      gatherTimer.current = undefined;
      const batch = gathered.current.splice(0);
      if (batch.length > 0) deliver(batch);
    };
    // The first open comes just after the page loaded its data, so whatever it reloads is not a
    // change the reader is waiting on. A later one follows a gap in which anything could have.
    let opens = 0;
    const connection = new LiveConnection(`${config.apiUrl}/api/v1/projects/${projectId}/events`, {
      onOpen: () => deliver([RESYNC], opens++ === 0 ? 0 : 1),
      onResync: () => deliver([RESYNC]),
      onNotice: (notice) => {
        // This tab's own writes already show here.
        if (notice.origin === clientId) return;
        gathered.current.push(notice);
        gatherTimer.current ??= setTimeout(flush, GATHER_MS);
      },
      onLive: (value) => {
        liveNow.current = value;
        setLive(value);
      },
    });
    connection.start();

    let hiddenTimer: ReturnType<typeof setTimeout> | undefined;
    const onVisibility = () => {
      if (document.hidden) {
        hiddenTimer = setTimeout(() => connection.stop(), HIDDEN_GRACE_MS);
        return;
      }
      clearTimeout(hiddenTimer);
      // A hidden tab's timers can be held back by the browser for up to a minute, the gathering
      // one included; what it has gathered is shown now rather than whenever that runs.
      clearTimeout(gatherTimer.current);
      flush();
      if (!connection.running) connection.start(); // reloads when it opens
      else if (!liveNow.current) deliver([RESYNC], 0);
    };
    const onFocus = () => {
      if (!liveNow.current && connection.running) deliver([RESYNC], 0);
    };
    document.addEventListener("visibilitychange", onVisibility);
    window.addEventListener("focus", onFocus);
    return () => {
      document.removeEventListener("visibilitychange", onVisibility);
      window.removeEventListener("focus", onFocus);
      clearTimeout(hiddenTimer);
      clearTimeout(gatherTimer.current);
      gatherTimer.current = undefined;
      gathered.current = [];
      connection.stop();
    };
  }, [projectId, deliver]);

  const subscribe = useCallback((listener: (notices: LiveNotice[]) => void) => {
    listeners.current.add(listener);
    return () => {
      listeners.current.delete(listener);
    };
  }, []);

  const release = useCallback(() => {
    const tags = held.current.size > 0 ? [...held.current] : [];
    held.current.clear();
    setPending(0);
    invalidate(tags);
  }, [invalidate]);

  const hold = useCallback(() => {
    holds.current += 1;
    let released = false;
    return () => {
      if (released) return;
      released = true;
      holds.current -= 1;
      if (holds.current === 0) release();
    };
  }, [release]);

  const reloadNow = useCallback(() => {
    if (held.current.size === 0) ALL_CORE_TAGS.forEach((tag) => held.current.add(tag));
    release();
  }, [release]);

  const value = useMemo<LiveNotices>(
    () => ({ live, pending, subscribe, hold, reloadNow }),
    [live, pending, subscribe, hold, reloadNow],
  );
  return <LiveNoticesContext.Provider value={value}>{children}</LiveNoticesContext.Provider>;
}
