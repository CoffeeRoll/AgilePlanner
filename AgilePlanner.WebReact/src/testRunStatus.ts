import { i18n } from "./i18n";

/** Shared status vocabularies for test runs (freeform strings server-side, so unknown
 * values still render - they just get a default chip). Each holds a catalog key, named labelKey
 * so that code still reading `.label` stops compiling instead of showing a key. */

type ChipColor = "default" | "info" | "success" | "warning" | "error";

export const RUN_STATUSES = [
  { value: "in-progress", labelKey: "testPlans.runStatus.inProgress", color: "info" },
  { value: "passed", labelKey: "testPlans.runStatus.passed", color: "success" },
  { value: "failed", labelKey: "testPlans.runStatus.failed", color: "error" },
  { value: "partial", labelKey: "testPlans.runStatus.partial", color: "warning" },
  { value: "aborted", labelKey: "testPlans.runStatus.aborted", color: "default" },
] as const satisfies readonly { value: string; labelKey: string; color: ChipColor }[];

export const runStatusInfo = (value: string): { value: string; label: string; color: ChipColor } => {
  const known = RUN_STATUSES.find((s) => s.value === value);
  return known ? { value, label: i18n.t(known.labelKey), color: known.color } : { value, label: value, color: "default" };
};

/** countKey is the run summary's "3 passed": a phrase per status, so no code lowercases a label. */
export const STEP_STATUSES = [
  { value: "pending", labelKey: "testPlans.stepStatus.pending", countKey: "testPlans.stepCounts.pending", color: "default" },
  { value: "passed", labelKey: "testPlans.stepStatus.passed", countKey: "testPlans.stepCounts.passed", color: "success" },
  { value: "failed", labelKey: "testPlans.stepStatus.failed", countKey: "testPlans.stepCounts.failed", color: "error" },
  { value: "partial", labelKey: "testPlans.stepStatus.partial", countKey: "testPlans.stepCounts.partial", color: "warning" },
  { value: "skipped", labelKey: "testPlans.stepStatus.skipped", countKey: "testPlans.stepCounts.skipped", color: "info" },
] as const satisfies readonly { value: string; labelKey: string; countKey: string; color: ChipColor }[];

export const stepStatusInfo = (value: string): { value: string; label: string; color: ChipColor } => {
  const known = STEP_STATUSES.find((s) => s.value === value);
  return known ? { value, label: i18n.t(known.labelKey), color: known.color } : { value, label: value, color: "default" };
};

/** Suggested overall outcome from the step results (the tester can override). */
export function suggestRunStatus(stepStatuses: string[]): string {
  if (stepStatuses.some((s) => s === "failed")) return "failed";
  if (stepStatuses.some((s) => s === "pending")) return "in-progress";
  if (stepStatuses.every((s) => s === "passed")) return "passed";
  return "partial"; // mix of passed/partial/skipped
}
