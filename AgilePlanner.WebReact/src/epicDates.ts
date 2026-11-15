import { formatDate } from "./format";
import { parseDay } from "./components/timeline/dates";
import { i18n } from "./i18n";
import type { CardDto } from "./types";

const fmtDate = (d?: string | null) =>
  d ? formatDate(parseDay(d), "monthDayYear") : null;

/** An epic's planned span as one line of text, or null when it has no dates at all. */
export const epicDates = (e: CardDto) =>
  e.startDate || e.dueDate
    ? i18n.t("epics.dates", { start: fmtDate(e.startDate) ?? "…", end: fmtDate(e.dueDate) ?? "…" })
    : null;
