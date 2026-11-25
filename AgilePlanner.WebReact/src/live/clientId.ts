/**
 * This tab's id. Every API request carries it (`X-Client-Id`), and the server puts it on the live
 * notices that request causes, so the tab can tell its own changes from everyone else's
 * (Specs/SSE.md). Made once per page load: the same person in two tabs is two readers, and each
 * should see what the other did.
 */
export const clientId: string =
  typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;

/** The header it travels in. */
export const CLIENT_ID_HEADER = "X-Client-Id";
