import { describe, expect, it, vi } from "vitest";
import { LiveConnection, type LiveConnectionHandlers } from "./liveConnection";
import { clientId } from "./clientId";
import type { LiveNotice } from "./notices";

/** A stream the test writes to, as the server would. */
function serverStream() {
  let controller!: ReadableStreamDefaultController<Uint8Array>;
  const body = new ReadableStream<Uint8Array>({ start: (c) => (controller = c) });
  const encoder = new TextEncoder();
  return {
    body,
    send: (event: string, data = "{}") => controller.enqueue(encoder.encode(`event: ${event}\ndata: ${data}\n\n`)),
    end: () => controller.close(),
    fail: (e: unknown) => controller.error(e),
  };
}

type Answer = { status: number; stream?: ReturnType<typeof serverStream> };

/**
 * A fetch that answers each call with the next prepared answer, and records the requests. As a
 * real fetch does, aborting the request errors the body it is reading.
 */
function fakeFetch(answers: Answer[]) {
  const requests: RequestInit[] = [];
  const fetch = vi.fn(async (_url: string | URL | Request, init?: RequestInit) => {
    requests.push(init ?? {});
    const next = answers.shift();
    if (!next) return new Promise<Response>(() => {});
    init?.signal?.addEventListener("abort", () => next.stream?.fail(new DOMException("aborted", "AbortError")));
    return new Response(next.stream?.body ?? null, { status: next.status });
  });
  return { fetch: fetch as unknown as typeof globalThis.fetch, requests, calls: () => fetch.mock.calls.length };
}

function recorder() {
  const heard: LiveNotice[] = [];
  const events: string[] = [];
  const handlers: LiveConnectionHandlers = {
    onOpen: () => events.push("open"),
    onNotice: (n) => heard.push(n),
    onResync: () => events.push("resync"),
    onLive: (live) => events.push(live ? "live" : "not live"),
  };
  return { heard, events, handlers };
}

const token = async () => "token-1";

describe("LiveConnection", () => {
  it("is live from the first message, passes on changes, and is not live once the stream drops", async () => {
    const stream = serverStream();
    const { fetch } = fakeFetch([{ status: 200, stream }]);
    const { heard, events, handlers } = recorder();
    const connection = new LiveConnection("/events", handlers, { fetch, token, retryDelays: [60_000] });

    connection.start();
    stream.send("heartbeat");
    await vi.waitFor(() => expect(events).toEqual(["live", "open"]));
    stream.send("change", '{"kind":"card","id":"42","action":"updated"}');
    await vi.waitFor(() => expect(heard).toEqual([{ kind: "card", id: "42", action: "updated" }]));
    stream.send("resync");
    await vi.waitFor(() => expect(events).toContain("resync"));

    stream.fail(new Error("network gone"));
    await vi.waitFor(() => expect(events.at(-1)).toBe("not live"));
    connection.stop();
  });

  it("authenticates with the bearer header and names its tab", async () => {
    const stream = serverStream();
    const { fetch, requests } = fakeFetch([{ status: 200, stream }]);
    const connection = new LiveConnection("/events", recorder().handlers, { fetch, token });

    connection.start();
    await vi.waitFor(() => expect(requests).toHaveLength(1));
    const headers = requests[0].headers as Record<string, string>;
    expect(headers.Authorization).toBe("Bearer token-1");
    expect(headers["X-Client-Id"]).toBe(clientId);
    connection.stop();
  });

  it("reconnects when an open stream ends, as it does when the token expires", async () => {
    const first = serverStream();
    const second = serverStream();
    const { fetch, calls } = fakeFetch([
      { status: 200, stream: first },
      { status: 200, stream: second },
    ]);
    const { events, handlers } = recorder();
    const connection = new LiveConnection("/events", handlers, { fetch, token, retryDelays: [0] });

    connection.start();
    first.send("heartbeat");
    await vi.waitFor(() => expect(events).toContain("open"));
    first.end();
    await vi.waitFor(() => expect(calls()).toBe(2));
    second.send("heartbeat");
    await vi.waitFor(() => expect(events.filter((e) => e === "open")).toHaveLength(2));
    connection.stop();
  });

  it("does not ask again when it is refused access", async () => {
    const { fetch, calls } = fakeFetch([{ status: 403 }, { status: 403 }]);
    const connection = new LiveConnection("/events", recorder().handlers, { fetch, token, retryDelays: [0] });

    connection.start();
    await vi.waitFor(() => expect(calls()).toBe(1));
    await new Promise((r) => setTimeout(r, 50));
    expect(calls()).toBe(1);
    expect(connection.running).toBe(false);
  });

  it("drops a stream that stays silent, such as one a proxy is buffering, and tries again", async () => {
    const silent = serverStream();
    const working = serverStream();
    const { fetch, calls } = fakeFetch([
      { status: 200, stream: silent },
      { status: 200, stream: working },
    ]);
    const { events, handlers } = recorder();
    const connection = new LiveConnection("/events", handlers, { fetch, token, retryDelays: [0], silenceLimit: 50 });

    connection.start();
    await vi.waitFor(() => expect(calls()).toBe(2));
    expect(events).not.toContain("open");
    working.send("heartbeat");
    await vi.waitFor(() => expect(events).toContain("open"));
    connection.stop();
  });

  it("stops for good when stopped, and starts afresh when started again", async () => {
    const first = serverStream();
    const second = serverStream();
    const { fetch, calls } = fakeFetch([
      { status: 200, stream: first },
      { status: 200, stream: second },
    ]);
    const { events, handlers } = recorder();
    const connection = new LiveConnection("/events", handlers, { fetch, token, retryDelays: [0] });

    connection.start();
    first.send("heartbeat");
    await vi.waitFor(() => expect(events).toContain("live"));
    connection.stop();
    expect(events.at(-1)).toBe("not live");
    await new Promise((r) => setTimeout(r, 50));
    expect(calls()).toBe(1);

    connection.start();
    second.send("heartbeat");
    await vi.waitFor(() => expect(events.filter((e) => e === "open")).toHaveLength(2));
    expect(calls()).toBe(2);
    connection.stop();
  });

  it("skips a message it cannot read rather than dropping the stream", async () => {
    const stream = serverStream();
    const { fetch } = fakeFetch([{ status: 200, stream }]);
    const { heard, handlers } = recorder();
    const connection = new LiveConnection("/events", handlers, { fetch, token });

    connection.start();
    stream.send("change", "not json");
    stream.send("change", '{"kind":"sprint","id":"7","action":"completed"}');
    await vi.waitFor(() => expect(heard).toEqual([{ kind: "sprint", id: "7", action: "completed" }]));
    connection.stop();
  });
});
