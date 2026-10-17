import { i18n } from "./i18n";

type ChipColor = "default" | "info" | "success" | "warning" | "error";

/** Requirement lifecycle states. Stored as freeform strings server-side so plugins/workflows can
 * extend them; this list is the presentation vocabulary the UI knows about, shared by the browse
 * hub and the editor. Each holds a catalog key; named labelKey so that code still reading
 * `.label` stops compiling instead of showing a key. */
export const REQUIREMENT_STATUSES = [
  { value: "draft", labelKey: "requirements.status.draft", color: "default" },
  { value: "in-review", labelKey: "requirements.status.inReview", color: "info" },
  { value: "approved", labelKey: "requirements.status.approved", color: "success" },
  { value: "implemented", labelKey: "requirements.status.implemented", color: "warning" },
  { value: "obsolete", labelKey: "requirements.status.obsolete", color: "error" },
] as const satisfies readonly { value: string; labelKey: string; color: ChipColor }[];

/** A known status, translated. An unknown one renders verbatim rather than disappearing. */
export const requirementStatusInfo = (value: string): { value: string; label: string; color: ChipColor } => {
  const known = REQUIREMENT_STATUSES.find((s) => s.value === value);
  return known ? { value, label: i18n.t(known.labelKey), color: known.color } : { value, label: value, color: "default" };
};
