/** One message of a server-sent events stream. */
export interface StreamEvent {
  event: string;
  data: string;
}

/**
 * Reads the `text/event-stream` format a chunk at a time, as it arrives over `fetch`.
 *
 * The browser's own `EventSource` parses this, but it cannot send an `Authorization` header, and
 * the API authenticates nothing else (Specs/SSE.md, "Considered and rejected"). The format is
 * small: lines of `field: value`, a blank line ending each message, and `:` starting a comment.
 * `id` and `retry` are ignored on purpose: there is no replay to resume from, and reconnecting is
 * the connection's decision, not the server's.
 *
 * A chunk can end anywhere, mid-line or between the two halves of a `\r\n`, so what does not yet
 * end in a line break is kept for the next chunk.
 */
export class EventStreamParser {
  private pending = "";
  private event = "";
  private data: string[] = [];

  /** Takes the next chunk of text and returns every message it completed. */
  push(chunk: string): StreamEvent[] {
    this.pending += chunk;
    const done: StreamEvent[] = [];
    for (;;) {
      const end = this.pending.search(/[\r\n]/);
      if (end < 0) break;
      const crlf = this.pending[end] === "\r" && this.pending[end + 1] === "\n";
      // A "\r" as the last character may be the first half of "\r\n": wait for the next chunk.
      if (this.pending[end] === "\r" && end + 1 === this.pending.length) break;
      const line = this.pending.slice(0, end);
      this.pending = this.pending.slice(end + (crlf ? 2 : 1));
      const message = this.line(line);
      if (message) done.push(message);
    }
    return done;
  }

  private line(line: string): StreamEvent | null {
    if (line === "") {
      const message = this.data.length > 0 ? { event: this.event || "message", data: this.data.join("\n") } : null;
      this.event = "";
      this.data = [];
      return message;
    }
    if (line.startsWith(":")) return null;
    const colon = line.indexOf(":");
    const field = colon < 0 ? line : line.slice(0, colon);
    let value = colon < 0 ? "" : line.slice(colon + 1);
    if (value.startsWith(" ")) value = value.slice(1);
    if (field === "event") this.event = value;
    else if (field === "data") this.data.push(value);
    return null;
  }
}
