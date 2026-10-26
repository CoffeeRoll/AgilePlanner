import type { ReadCallback } from "i18next";
import { afterEach, describe, expect, it, vi } from "vitest";
import { pluginCatalogBackend, pluginNamespaces, setPluginCatalogs } from "./pluginTranslations";

/** The backend's answer for one language and namespace, as a promise. */
function read(language: string, namespace: string): Promise<unknown> {
  return new Promise((resolve, reject) => {
    const callback: ReadCallback = (error, data) => (error ? reject(error) : resolve(data));
    pluginCatalogBackend.read(language, namespace, callback);
  });
}

const TRIAGE = "AgilePlanner.Plugins.Triage";

describe("plugin catalogs", () => {
  afterEach(() => setPluginCatalogs(new Map()));

  it("reads a plugin's catalog into the namespace named for its package", async () => {
    setPluginCatalogs(new Map([[TRIAGE, { "en-US": async () => ({ fields: { title: "Triage" } }) }]]));

    expect(pluginNamespaces()).toEqual([TRIAGE]);
    expect(await read("en-US", TRIAGE)).toEqual({ fields: { title: "Triage" } });
  });

  /** i18next asks for core's namespace and for languages a plugin does not ship; neither is an error. */
  it("answers nothing for a namespace or a language it has no file for", async () => {
    setPluginCatalogs(new Map([[TRIAGE, { "en-US": async () => ({ fields: { title: "Triage" } }) }]]));

    expect(await read("en-US", "translation")).toEqual({});
    expect(await read("de-DE", TRIAGE)).toEqual({});
  });

  /** So text a plugin hard-codes stands out on screen beside its translated words, as in core. */
  it("gives the pseudo-locale the plugin's en-US words, made strange", async () => {
    setPluginCatalogs(new Map([[TRIAGE, { "en-US": async () => ({ fields: { title: "Triage" } }) }]]));

    const pseudo = (await read("en-XA", TRIAGE)) as { fields: { title: string } };

    expect(pseudo.fields.title).not.toBe("Triage");
    expect(pseudo.fields.title.normalize("NFD").replace(/[^A-Za-z]/g, "")).toContain("Triage");
  });

  /** One plugin's unreadable file costs that plugin its translations, not the app its start. */
  it("answers nothing when a file cannot be read", async () => {
    const error = vi.spyOn(console, "error").mockImplementation(() => {});
    setPluginCatalogs(new Map([[TRIAGE, { "en-US": () => Promise.reject(new Error("HTTP 404")) }]]));

    expect(await read("en-US", TRIAGE)).toEqual({});
    expect(error).toHaveBeenCalled();
    error.mockRestore();
  });
});
