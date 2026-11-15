import { i18n } from "./i18n";

/**
 * Priorities, highest first. Each holds a catalog key, not text: priorityLabel() gives the text.
 * Named labelKey so that code still reading `.label` stops compiling instead of showing a key.
 */
export const PRIORITIES = [
  { value: 5, labelKey: "cards.priority.veryHigh" },
  { value: 4, labelKey: "cards.priority.high" },
  { value: 3, labelKey: "cards.priority.medium" },
  { value: 2, labelKey: "cards.priority.low" },
  { value: 1, labelKey: "cards.priority.veryLow" },
] as const;

export function priorityLabel(value?: number | null): string | null {
  const priority = PRIORITIES.find((p) => p.value === value);
  return priority ? i18n.t(priority.labelKey) : null;
}
