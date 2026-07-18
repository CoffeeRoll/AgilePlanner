import { describe, expect, it } from "vitest";
import { toCsv } from "./csv";

describe("toCsv", () => {
  it("joins rows with CRLF and cells with commas", () => {
    expect(toCsv([["a", "b"], [1, 2]])).toBe("a,b\r\n1,2");
  });

  it("quotes cells containing commas, quotes, or newlines", () => {
    expect(toCsv([["hello, world"]])).toBe('"hello, world"');
    expect(toCsv([['say "hi"']])).toBe('"say ""hi"""');
    expect(toCsv([["line1\nline2"]])).toBe('"line1\nline2"');
  });

  it("renders null/undefined as empty cells and keeps plain values unquoted", () => {
    expect(toCsv([[null, undefined, "x", 0, false]])).toBe(",,x,0,false");
  });
});
