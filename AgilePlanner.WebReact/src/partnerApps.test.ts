import { describe, expect, it } from "vitest";
import { hasUnsavedChanges, toDraft } from "./partnerApps";
import type { PartnerAppDto } from "./types";

/**
 * The partner-apps editor's two decisions.
 *
 * The menu is saved as a whole rather than row by row, because it is one settings value whose order
 * is the order of its array. That makes the dirty check load-bearing: get it wrong one way and an
 * administrator cannot save, the other way and the button never settles.
 *
 * The trap in both is the same. A PROVIDER entry's address belongs to the deployment and is
 * resolved server-side, so the stored copy carries an address the draft must not - and comparing
 * the two naively reports a change nobody made, forever.
 */

const stored = (over: Partial<PartnerAppDto> = {}): PartnerAppDto => ({
  label: "Source control",
  url: "https://gitea.example.test",
  provider: null,
  enabled: true,
  resolved: true,
  ...over,
});

describe("toDraft", () => {
  it("keeps a typed address", () => {
    expect(toDraft([stored()])[0]).toMatchObject({
      label: "Source control",
      url: "https://gitea.example.test",
      provider: null,
    });
  });

  it("drops a provider entry's resolved address", () => {
    // Carrying it would send it back on the next save, where the server refuses an entry holding
    // both a provider and an address.
    const draft = toDraft([stored({ provider: "Gitea" })])[0];
    expect(draft.provider).toBe("Gitea");
    expect(draft.url).toBeNull();
  });
});

describe("hasUnsavedChanges", () => {
  it("is false for an untouched draft", () => {
    const server = [stored(), stored({ label: "Wiki", url: "https://wiki.example.test" })];
    expect(hasUnsavedChanges(toDraft(server), server)).toBe(false);
  });

  it("is false for an untouched draft of provider entries", () => {
    // THE REGRESSION THIS EXISTS FOR. The stored entry carries a resolved address and the draft
    // carries null, so a naive comparison calls it dirty the moment the page loads and the save
    // button never settles.
    const server = [stored({ provider: "Gitea", url: "https://gitea.example.test" })];
    expect(hasUnsavedChanges(toDraft(server), server)).toBe(false);
  });

  it("notices a renamed entry", () => {
    const server = [stored()];
    const draft = toDraft(server);
    draft[0].label = "Git";
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });

  it("notices a changed address", () => {
    const server = [stored()];
    const draft = toDraft(server);
    draft[0].url = "https://elsewhere.example.test";
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });

  it("notices a switch between typed and deployment", () => {
    const server = [stored()];
    const draft = toDraft(server);
    draft[0] = { ...draft[0], provider: "Gitea", url: null };
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });

  it("notices a different provider", () => {
    const server = [stored({ provider: "Gitea" })];
    const draft = toDraft(server);
    draft[0].provider = "WikiJs";
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });

  it("notices being switched off", () => {
    const server = [stored()];
    const draft = toDraft(server);
    draft[0].enabled = false;
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });

  it("notices an added or removed entry", () => {
    const server = [stored()];
    expect(hasUnsavedChanges([], server)).toBe(true);
    expect(hasUnsavedChanges([...toDraft(server), ...toDraft(server)], server)).toBe(true);
  });

  it("notices a reorder", () => {
    // Order is the only thing that distinguishes these two, and it is the whole point of the drag.
    const server = [stored({ label: "First" }), stored({ label: "Second" })];
    const draft = toDraft(server).reverse();
    expect(hasUnsavedChanges(draft, server)).toBe(true);
  });
});
