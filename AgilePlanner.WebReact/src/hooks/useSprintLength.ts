import { useTranslation } from "react-i18next";
import { daysBetween, sprintLength } from "../sprintSchedule";

/**
 * How long a sprint runs, for the hint under its dates: "2 weeks" for a whole number of weeks,
 * "10 days" otherwise, counting its first and last day, and nothing for an end before the start.
 * Shared by the dialogs that create sprints.
 */
export function useSprintLength() {
  const { t } = useTranslation();
  return (start: string, end: string): string | null => {
    if (daysBetween(start, end) < 0) return null;
    const days = sprintLength(start, end);
    return days % 7 === 0 ? t("sprints.new.lengthWeeks", { count: days / 7 }) : t("sprints.new.lengthDays", { count: days });
  };
}
