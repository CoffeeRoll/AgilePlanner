import { useTranslation } from "react-i18next";
import { daysBetween, sprintLength } from "../sprintSchedule";

/** A length in days as people say it: "2 weeks" for a whole number of weeks, "10 days" otherwise. */
export function useLengthText() {
  const { t } = useTranslation();
  return (days: number): string =>
    days % 7 === 0 ? t("sprints.new.lengthWeeks", { count: days / 7 }) : t("sprints.new.lengthDays", { count: days });
}

/**
 * How long a sprint runs, for the hint under its dates, counting its first and last day, and
 * nothing for an end before the start. Shared by the dialogs that create sprints.
 */
export function useSprintLength() {
  const lengthText = useLengthText();
  return (start: string, end: string): string | null =>
    daysBetween(start, end) < 0 ? null : lengthText(sprintLength(start, end));
}
