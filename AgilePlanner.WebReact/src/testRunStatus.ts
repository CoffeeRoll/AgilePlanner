/** Shared status vocabularies for test runs (freeform strings server-side, so unknown
 * values still render — they just get a default chip). */

type ChipColor = "default" | "info" | "success" | "warning" | "error";

export const RUN_STATUSES: { value: string; label: string; color: ChipColor }[] = [
  { value: "in-progress", label: "In progress", color: "info" },
  { value: "passed", label: "Passed", color: "success" },
  { value: "failed", label: "Failed", color: "error" },
  { value: "partial", label: "Partial", color: "warning" },
  { value: "aborted", label: "Aborted", color: "default" },
];

export const runStatusInfo = (value: string) =>
  RUN_STATUSES.find((s) => s.value === value) ?? { value, label: value, color: "default" as ChipColor };

export const STEP_STATUSES: { value: string; label: string; color: ChipColor }[] = [
  { value: "pending", label: "Pending", color: "default" },
  { value: "passed", label: "Passed", color: "success" },
  { value: "failed", label: "Failed", color: "error" },
  { value: "partial", label: "Partial", color: "warning" },
  { value: "skipped", label: "Skipped", color: "info" },
];

export const stepStatusInfo = (value: string) =>
  STEP_STATUSES.find((s) => s.value === value) ?? { value, label: value, color: "default" as ChipColor };

/** Suggested overall outcome from the step results (the tester can override). */
export function suggestRunStatus(stepStatuses: string[]): string {
  if (stepStatuses.some((s) => s === "failed")) return "failed";
  if (stepStatuses.some((s) => s === "pending")) return "in-progress";
  if (stepStatuses.every((s) => s === "passed")) return "passed";
  return "partial"; // mix of passed/partial/skipped
}
