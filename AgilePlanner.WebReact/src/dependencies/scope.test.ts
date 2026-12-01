import { describe, expect, it } from "vitest";
import { dependenciesPath, scopeArgs, scopeFromSearch, scopeSearch, type DependencyScope } from "./scope";

const read = (query: string) => scopeFromSearch(new URLSearchParams(query));

describe("a dependency graph's scope in its URL", () => {
  it.each<[string, DependencyScope]>([
    ["?sprint=14", { kind: "sprint", id: 14 }],
    ["?container=55", { kind: "container", id: 55 }],
    ["?card=123&depth=2", { kind: "card", id: 123, depth: 2 }],
    ["?backlog", { kind: "backlog" }],
    ["?all", { kind: "all" }],
  ])("reads %s and writes it back", (query, scope) => {
    expect(read(query)).toEqual(scope);
    expect(scopeSearch(scope)).toBe(query);
  });

  it("gives a card scope a depth of 2 to 3", () => {
    expect(read("?card=1")).toEqual({ kind: "card", id: 1, depth: 2 });
    expect(read("?card=1&depth=9")).toEqual({ kind: "card", id: 1, depth: 3 });
    expect(read("?card=1&depth=0")).toEqual({ kind: "card", id: 1, depth: 2 });
  });

  it("names no scope for an empty or broken query", () => {
    expect(read("")).toBeNull();
    expect(read("?sprint=abc")).toBeNull();
    expect(read("?sprint=-3")).toBeNull();
  });

  it("builds the page path and the API arguments", () => {
    expect(dependenciesPath(7)).toBe("/projects/7/dependencies");
    expect(dependenciesPath(7, { kind: "sprint", id: 3 })).toBe("/projects/7/dependencies?sprint=3");
    expect(dependenciesPath(7, { kind: "sprint", id: 3 }, true)).toBe("/projects/7/dependencies?sprint=3&problems");
    expect(dependenciesPath(7, undefined, true)).toBe("/projects/7/dependencies?problems");
    expect(scopeArgs({ kind: "backlog" })).toEqual({ scope: "backlog", id: null, depth: null });
    expect(scopeArgs({ kind: "all" })).toEqual({ scope: "all", id: null, depth: null });
    expect(scopeArgs({ kind: "card", id: 4, depth: 1 })).toEqual({ scope: "card", id: 4, depth: 1 });
  });
});
