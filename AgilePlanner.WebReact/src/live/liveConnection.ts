import { getAccessToken } from "../auth";
import { CLIENT_ID_HEADER, clientId } from "./clientId";
import { EventStreamParser } from "./eventStream";
import type { LiveNotice } from "./notices";

export interface LiveConnectionHandlers {
  /** The stream has opened: the page reloads what it shows (Specs/SSE.md, rule 3). */
  onOpen(): void;
  /** One change, from any tab including this one. */
  onNotice(notice: LiveNotice): void;
  /** The server dropped notices for this reader: the page reloads everything. */
  onResync(): void;
  /** Whether the stream is live: open, and heard from recently. */
  onLive(live: boolean): void;
}

export interface LiveConnectionOptions {
  fetch?: typeof fetch;
  token?: () => Promise<string | null>;
  /** The waits between failed attempts; the last one repeats. */
  retryDelays?: number[];
  /** How long the stream may say nothing before it is taken for dead. */
  silenceLimit?: number;
}

/** Back off after failures, so a server that is down is not asked every second. */
const RETRY_DELAYS = [1_000, 2_000, 5_000, 10_000, 30_000];

/** Two missed heartbeats (the server sends one every 20 seconds) and a margin. */
const SILENCE_LIMIT = 45_000;

/** A stream that ends sooner than this after opening is treated as a failure, not a normal end. */
const SHORTEST_NORMAL_STREAM = 2_000;

type Outcome = "ended" | "failed" | "refused";

/**
 * One project's live stream, kept open until stopped.
 *
 * Opened with `fetch` rather than `EventSource`, which cannot send the `Authorization` header the
 * API authenticates with. That makes reconnecting this code's job:
 *
 * - **A stream that ends after it opened** reconnects at once. The server ends every stream when
 *   the reader's token expires, and a fresh token is what the next attempt brings.
 * - **A stream that fails to open** (a network error, a server restarting, a proxy that buffers
 *   it and so never delivers the first heartbeat) is retried after a growing wait.
 * - **A refusal** (no access to the project) is not retried: asking again will not change it.
 * - **Silence** longer than {@link SILENCE_LIMIT} is a dead connection, however open it looks, and
 *   is dropped and reopened.
 *
 * It is live from the first message until the connection drops, and not otherwise, so a page
 * relying on it falls back to its own polling whenever it cannot hear.
 */
export class LiveConnection {
  private stopped = true;
  private controller: AbortController | null = null;
  private wake: (() => void) | null = null;
  private failures = 0;
  private live = false;
  /** Counts starts, so a loop left over from before a stop and start knows to end. */
  private run = 0;

  constructor(
    private readonly url: string,
    private readonly handlers: LiveConnectionHandlers,
    private readonly options: LiveConnectionOptions = {},
  ) {}

  /** Whether the connection is running (not whether it is live). */
  get running(): boolean {
    return !this.stopped;
  }

  start(): void {
    if (!this.stopped) return;
    this.stopped = false;
    this.failures = 0;
    void this.loop(++this.run);
  }

  stop(): void {
    this.stopped = true;
    this.controller?.abort();
    this.wake?.();
    this.setLive(false);
  }

  private current(run: number): boolean {
    return !this.stopped && run === this.run;
  }

  private async loop(run: number): Promise<void> {
    while (this.current(run)) {
      const opened = Date.now();
      const outcome = await this.attempt(run);
      if (!this.current(run)) return;
      if (outcome === "refused") {
        this.stopped = true;
        return;
      }
      if (outcome === "ended" && Date.now() - opened >= SHORTEST_NORMAL_STREAM) {
        this.failures = 0;
        continue;
      }
      this.failures += 1;
      const delays = this.options.retryDelays ?? RETRY_DELAYS;
      const delay = delays[Math.min(this.failures, delays.length) - 1] ?? 0;
      await this.pause(delay + Math.random() * delay * 0.2);
    }
  }

  private async attempt(run: number): Promise<Outcome> {
    const controller = new AbortController();
    this.controller = controller;
    const limit = this.options.silenceLimit ?? SILENCE_LIMIT;
    let silence: ReturnType<typeof setTimeout> | undefined;
    const listen = () => {
      clearTimeout(silence);
      silence = setTimeout(() => controller.abort(), limit);
    };
    let opened = false;
    try {
      const token = await (this.options.token ?? getAccessToken)();
      if (!token || !this.current(run)) return "failed";
      const response = await (this.options.fetch ?? fetch)(this.url, {
        headers: { Authorization: `Bearer ${token}`, Accept: "text/event-stream", [CLIENT_ID_HEADER]: clientId },
        signal: controller.signal,
        cache: "no-store",
      });
      if (response.status === 403 || response.status === 404) return "refused";
      if (!response.ok || !response.body) return "failed";

      listen();
      const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
      const parser = new EventStreamParser();
      for (;;) {
        const { value, done } = await reader.read();
        if (done) break;
        for (const message of parser.push(value)) {
          listen();
          if (!this.current(run)) return "ended";
          if (!opened) {
            opened = true;
            this.setLive(true);
            this.handlers.onOpen();
          }
          if (message.event === "change") {
            const notice = parse(message.data);
            if (notice) this.handlers.onNotice(notice);
          } else if (message.event === "resync") {
            this.handlers.onResync();
          }
        }
      }
      return opened ? "ended" : "failed";
    } catch {
      // Stopped, silent too long, or the network failed.
      return opened ? "ended" : "failed";
    } finally {
      clearTimeout(silence);
      if (run === this.run) this.setLive(false);
    }
  }

  private pause(ms: number): Promise<void> {
    return new Promise((resolve) => {
      const timer = setTimeout(done, ms);
      function done() {
        clearTimeout(timer);
        resolve();
      }
      this.wake = done;
    });
  }

  private setLive(live: boolean): void {
    if (this.live === live) return;
    this.live = live;
    this.handlers.onLive(live);
  }
}

/** A notice, or null for a message this version cannot read; one bad message is not a reason to drop the stream. */
function parse(data: string): LiveNotice | null {
  try {
    const value: unknown = JSON.parse(data);
    return value && typeof value === "object" && typeof (value as LiveNotice).kind === "string" ? (value as LiveNotice) : null;
  } catch {
    return null;
  }
}
