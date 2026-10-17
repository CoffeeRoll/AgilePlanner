import { i18n } from "./i18n";

type ChipColor = "default" | "info" | "success" | "warning" | "error";

/** Test-plan lifecycle statuses. Stored as freeform strings so future workflows can extend
 * them; the UI falls back to showing an unknown value verbatim. Each holds a catalog key, named
 * labelKey so that code still reading `.label` stops compiling instead of showing a key. */
export const PLAN_STATUSES = [
  { value: "draft", labelKey: "testPlans.status.draft", color: "default" },
  { value: "ready", labelKey: "testPlans.status.ready", color: "info" },
  { value: "in-progress", labelKey: "testPlans.status.inProgress", color: "warning" },
  { value: "passed", labelKey: "testPlans.status.passed", color: "success" },
  { value: "failed", labelKey: "testPlans.status.failed", color: "error" },
] as const satisfies readonly { value: string; labelKey: string; color: ChipColor }[];

export function planStatusInfo(value: string): { value: string; label: string; color: ChipColor } {
  const known = PLAN_STATUSES.find((s) => s.value === value);
  return known ? { value, label: i18n.t(known.labelKey), color: known.color } : { value, label: value, color: "default" };
}
