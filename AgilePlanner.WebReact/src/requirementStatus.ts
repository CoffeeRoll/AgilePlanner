/** Requirement lifecycle states. Stored as freeform strings server-side so plugins/workflows can
 * extend them; this list is the presentation vocabulary the UI knows about, shared by the browse
 * hub and the editor. An unknown value renders verbatim rather than disappearing. */
export const REQUIREMENT_STATUSES: {
  value: string;
  label: string;
  color: "default" | "info" | "success" | "warning" | "error";
}[] = [
  { value: "draft", label: "Draft", color: "default" },
  { value: "in-review", label: "In review", color: "info" },
  { value: "approved", label: "Approved", color: "success" },
  { value: "implemented", label: "Implemented", color: "warning" },
  { value: "obsolete", label: "Obsolete", color: "error" },
];

export const requirementStatusInfo = (value: string) =>
  REQUIREMENT_STATUSES.find((s) => s.value === value) ?? { value, label: value, color: "default" as const };
