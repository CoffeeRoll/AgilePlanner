import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import { prefKeys } from "./prefs";
import { readJsonPref, readPref, removePref, writeJsonPref, writePref } from "./storage";

/**
 * A preference is a convenience. Losing one must always beat failing.
 *
 * `localStorage` is absent outside a browser, its property getter throws when site data is
 * blocked, and `setItem` throws over quota. Before `storage.ts` only `auth.ts` knew that; nine
 * other files read it bare (Specs/CodeQualityReview.md D1), the worst being `ThemeModeProvider`,
 * which reads in a `useState` initializer and wraps the whole app - so a user browsing privately
 * got a blank page, not a forgotten theme.
 */

/** Installs a fake `localStorage`, returning a restore function. */
function withStorage(fake: unknown) {
  const had = Object.prototype.hasOwnProperty.call(globalThis, "localStorage");
  const prev = (globalThis as Record<string, unknown>).localStorage;
  Object.defineProperty(globalThis, "localStorage", {
    value: fake,
    configurable: true,
    writable: true,
  });
  return () => {
    if (had) {
      Object.defineProperty(globalThis, "localStorage", {
        value: prev,
        configurable: true,
        writable: true,
      });
    } else {
      delete (globalThis as Record<string, unknown>).localStorage;
    }
  };
}

/** A working store, so the happy path is covered by the same suite as the failures. */
function memoryStorage() {
  const map = new Map<string, string>();
  return {
    getItem: (k: string) => map.get(k) ?? null,
    setItem: (k: string, v: string) => void map.set(k, v),
    removeItem: (k: string) => void map.delete(k),
  };
}

/** Every access throws, the way a browser with site data blocked behaves. */
const hostileStorage = {
  getItem() {
    throw new Error("The operation is insecure.");
  },
  setItem() {
    throw new Error("The operation is insecure.");
  },
  removeItem() {
    throw new Error("The operation is insecure.");
  },
};

let restore: (() => void) | null = null;
afterEach(() => {
  restore?.();
  restore = null;
});

describe("storage: the working case", () => {
  it("round-trips a string", () => {
    restore = withStorage(memoryStorage());
    writePref("k", "v");
    expect(readPref("k")).toBe("v");
  });

  it("round-trips JSON", () => {
    restore = withStorage(memoryStorage());
    writeJsonPref("k", { a: [1, 2] });
    expect(readJsonPref("k", null)).toEqual({ a: [1, 2] });
  });

  it("removes", () => {
    restore = withStorage(memoryStorage());
    writePref("k", "v");
    removePref("k");
    expect(readPref("k")).toBeNull();
  });

  it("returns the fallback for a key that was never written", () => {
    restore = withStorage(memoryStorage());
    expect(readPref("absent")).toBeNull();
    expect(readJsonPref("absent", "fallback")).toBe("fallback");
  });
});

describe("storage: when the browser refuses", () => {
  it("reads as absent instead of throwing", () => {
    restore = withStorage(hostileStorage);
    expect(() => readPref("k")).not.toThrow();
    expect(readPref("k")).toBeNull();
  });

  it("writes and removes without throwing", () => {
    restore = withStorage(hostileStorage);
    expect(() => writePref("k", "v")).not.toThrow();
    expect(() => writeJsonPref("k", { a: 1 })).not.toThrow();
    expect(() => removePref("k")).not.toThrow();
  });

  it("falls back on a JSON read", () => {
    restore = withStorage(hostileStorage);
    expect(readJsonPref("k", "fallback")).toBe("fallback");
  });

  /**
   * The property access itself throws when site data is blocked, before any method is called. A
   * `typeof localStorage === "undefined"` check alone does not survive this, which is why reading
   * the global is inside the try.
   */
  it("survives a global whose getter throws", () => {
    const had = Object.prototype.hasOwnProperty.call(globalThis, "localStorage");
    const prev = (globalThis as Record<string, unknown>).localStorage;
    Object.defineProperty(globalThis, "localStorage", {
      get() {
        throw new Error("The operation is insecure.");
      },
      configurable: true,
    });
    restore = () => {
      if (had) {
        Object.defineProperty(globalThis, "localStorage", {
          value: prev,
          configurable: true,
          writable: true,
        });
      } else {
        delete (globalThis as Record<string, unknown>).localStorage;
      }
    };

    expect(() => readPref("k")).not.toThrow();
    expect(readPref("k")).toBeNull();
    expect(() => writePref("k", "v")).not.toThrow();
  });

  it("survives no localStorage at all, as in node or SSR", () => {
    restore = withStorage(undefined);
    expect(readPref("k")).toBeNull();
    expect(() => writePref("k", "v")).not.toThrow();
  });
});

describe("storage: corrupt values", () => {
  /**
   * Stored JSON is parsed at startup by whoever wrote it. A half-written or hand-edited value
   * would otherwise throw from a render path, which is the same blank-page failure as a blocked
   * store, just rarer.
   */
  it("falls back rather than throwing on unparseable JSON", () => {
    restore = withStorage(memoryStorage());
    writePref("k", "{not json");
    expect(readJsonPref("k", "fallback")).toBe("fallback");
  });

  it("does not throw when asked to store a circular value", () => {
    restore = withStorage(memoryStorage());
    const circular: Record<string, unknown> = {};
    circular.self = circular;
    expect(() => writeJsonPref("k", circular)).not.toThrow();
  });
});

describe("prefKeys", () => {
  it("prefixes every key with agileplanner., including the four that used to be bare", () => {
    const values = [
      prefKeys.theme,
      prefKeys.sidebarProject,
      prefKeys.sidebarCollapsed,
      prefKeys.planningPanels(1),
      prefKeys.planningLayout(1),
      prefKeys.planningColumns(1),
      prefKeys.planningHideCompleted(1),
      prefKeys.planningSort(1),
      prefKeys.timelineOrder(1),
      prefKeys.timelineCollapsed(1),
      prefKeys.boardLanes(1),
      prefKeys.lastCardType(1),
      prefKeys.listView("sprints"),
      prefKeys.listView("epics"),
      prefKeys.listView("requirements"),
      prefKeys.listView("testplans"),
    ];
    for (const v of values) {
      expect(v.startsWith("agileplanner.")).toBe(true);
    }
  });

  it("gives each list-view page its own key", () => {
    const keys = (["sprints", "epics", "requirements", "testplans"] as const).map(prefKeys.listView);
    expect(new Set(keys).size).toBe(4);
  });
});

/**
 * The structural half, and the one that decays.
 *
 * `localStorage.getItem(...)` is shorter to type than importing a helper and reads perfectly
 * reasonably in review. Nothing else in the suite would notice a new bare access: it works on
 * every developer's machine and in CI, and only fails for a user who blocks site data - which is
 * exactly how nine files came to have one.
 */
describe("only storage.ts touches localStorage", () => {
  const SRC = join(import.meta.dirname, ".");
  const ALLOWED = new Set(["storage.ts", "storage.test.ts"]);

  function sourceFiles(dir: string): string[] {
    const out: string[] = [];
    for (const entry of readdirSync(dir)) {
      const full = join(dir, entry);
      if (statSync(full).isDirectory()) {
        out.push(...sourceFiles(full));
      } else if (/\.tsx?$/.test(entry)) {
        out.push(full);
      }
    }
    return out;
  }

  /**
   * Comments are stripped first. Several files legitimately explain in prose why they go through
   * `storage.ts`, and a guard that flagged the explanation would train people to delete the
   * explanation.
   */
  const stripComments = (src: string) =>
    src.replace(/\/\*[\s\S]*?\*\//g, "").replace(/\/\/[^\n]*/g, "");

  it("finds no bare localStorage access anywhere else", () => {
    const files = sourceFiles(SRC);
    // A guard that scans zero files passes by finding nothing, so prove it is actually looking.
    expect(files.length).toBeGreaterThan(50);

    const offenders = files
      .filter((f) => !ALLOWED.has(f.slice(SRC.length + 1)))
      .filter((f) => /\blocalStorage\b/.test(stripComments(readFileSync(f, "utf8"))))
      .map((f) => f.slice(SRC.length + 1));

    expect(
      offenders,
      "These files reach localStorage directly instead of going through storage.ts, so they " +
        "throw for a user who blocks site data: " + offenders.join(", "),
    ).toEqual([]);
  });
});
