/** Test-plan lifecycle statuses. Stored as freeform strings so future workflows can extend
 * them; the UI falls back to showing an unknown value verbatim. */
export const PLAN_STATUSES: {
  value: string;
  label: string;
  color: "default" | "info" | "success" | "warning" | "error";
}[] = [
  { value: "draft", label: "Draft", color: "default" },
  { value: "ready", label: "Ready", color: "info" },
  { value: "in-progress", label: "In progress", color: "warning" },
  { value: "passed", label: "Passed", color: "success" },
  { value: "failed", label: "Failed", color: "error" },
];

export function planStatusInfo(value: string) {
  return PLAN_STATUSES.find((s) => s.value === value) ?? { value, label: value, color: "default" as const };
}
