import { describe, expect, it } from "vitest";
import { EventStreamParser } from "./eventStream";

describe("EventStreamParser", () => {
  it("reads a message ended by a blank line", () => {
    const parser = new EventStreamParser();
    expect(parser.push('event: change\ndata: {"kind":"card"}\n\n')).toEqual([{ event: "change", data: '{"kind":"card"}' }]);
  });

  it("keeps a message that arrives in pieces until it is complete", () => {
    const parser = new EventStreamParser();
    expect(parser.push("event: cha")).toEqual([]);
    expect(parser.push('nge\ndata: {"id"')).toEqual([]);
    expect(parser.push(':"42"}\n')).toEqual([]);
    expect(parser.push("\n")).toEqual([{ event: "change", data: '{"id":"42"}' }]);
  });

  it("accepts every kind of line break, including CRLF split across chunks", () => {
    const parser = new EventStreamParser();
    expect(parser.push("event: heartbeat\r")).toEqual([]);
    expect(parser.push("\ndata: {}\r\n\r\nevent: resync\rdata: {}\r\r")).toEqual([{ event: "heartbeat", data: "{}" }]);
    // The last "\r" might have been half of "\r\n", so the message waits for the next chunk.
    expect(parser.push("\n")).toEqual([{ event: "resync", data: "{}" }]);
  });

  it("returns several messages from one chunk, in order", () => {
    const parser = new EventStreamParser();
    const events = parser.push("event: a\ndata: 1\n\nevent: b\ndata: 2\n\n");
    expect(events.map((e) => e.event)).toEqual(["a", "b"]);
  });

  it("joins multi-line data with newlines and names an unnamed message 'message'", () => {
    const parser = new EventStreamParser();
    expect(parser.push("data: one\ndata: two\n\n")).toEqual([{ event: "message", data: "one\ntwo" }]);
  });

  it("ignores comments, ids, retry hints and a message with no data", () => {
    const parser = new EventStreamParser();
    expect(parser.push(": keep-alive\nid: 7\nretry: 100\n\nevent: empty\n\n")).toEqual([]);
  });

  it("keeps a value's own leading space beyond the one after the colon", () => {
    const parser = new EventStreamParser();
    expect(parser.push("data:  two spaces\n\n")).toEqual([{ event: "message", data: " two spaces" }]);
  });
});
