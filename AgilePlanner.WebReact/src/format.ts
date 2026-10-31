import { i18n } from "./i18n";

const relativeFormatters = new Map<string, Intl.RelativeTimeFormat>();

/**
 * Compact relative time ("2d ago") for list timestamps, in the app's locale. Narrow and always
 * numeric, which in en-US prints exactly what the hand-built English did: "1d ago", never
 * "yesterday". Intl has no "just now", so that one is in the catalog.
 */
export function timeAgo(iso: string): string {
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return i18n.t("common.justNow");
  const units: [number, Intl.RelativeTimeFormatUnit][] = [
    [60, "minute"],
    [3600, "hour"],
    [86400, "day"],
    [2592000, "month"],
    [31536000, "year"],
  ];
  let value = s;
  let unit: Intl.RelativeTimeFormatUnit = "second";
  for (let i = units.length - 1; i >= 0; i--) {
    if (s >= units[i][0]) {
      value = s / units[i][0];
      unit = units[i][1];
      break;
    }
  }
  const locale = i18n.language;
  let formatter = relativeFormatters.get(locale);
  if (!formatter) {
    formatter = new Intl.RelativeTimeFormat(locale, { style: "narrow", numeric: "always" });
    relativeFormatters.set(locale, formatter);
  }
  return formatter.format(-Math.floor(value), unit);
}

/** A one-line plain-text description snippet from a markdown body, for browse cards. */
export function snippet(body: string, max = 160): string {
  const text = body.replace(/[#*_`>-]/g, " ").replace(/\s+/g, " ").trim();
  return text.length > max ? `${text.slice(0, max)}…` : text;
}

/**
 * The date formats the app uses, named by the fields they show. Every date on screen is one of
 * these, so changing how a kind of date reads is one edit here.
 *
 * The comments show en-US. Other locales order and translate the same fields their own way.
 */
const DATE_FORMATS = {
  /** 10/16/2026 */
  date: { year: "numeric", month: "numeric", day: "numeric" },
  /** 10/16/2026, 3:04:05 PM */
  dateTime: { year: "numeric", month: "numeric", day: "numeric", hour: "numeric", minute: "numeric", second: "numeric" },
  /** Oct 16 */
  monthDay: { month: "short", day: "numeric" },
  /** Oct 16, 2026 */
  monthDayYear: { month: "short", day: "numeric", year: "numeric" },
  /** Oct 2026 */
  monthYear: { month: "short", year: "numeric" },
  /** Friday, October 16 */
  weekdayMonthDay: { weekday: "long", month: "long", day: "numeric" },
} satisfies Record<string, Intl.DateTimeFormatOptions>;

export type DateFormat = keyof typeof DATE_FORMATS;

// Building a formatter is the expensive part, and a table formats hundreds of dates.
const formatters = new Map<string, Intl.DateTimeFormat>();

/**
 * A date in the app's locale (Specs/Internationalization.md 5.4).
 *
 * The reason this exists: `toLocaleDateString()` with no locale formats in the BROWSER's, so a
 * reader whose browser was en-GB saw 16/10/2026 beside en-US text. localeFormatting.test.ts keeps
 * the rest of the source from calling it directly.
 *
 * A string is parsed with `new Date(value)`, as the call sites did before. Calendar days stored at
 * UTC midnight still want `parseDay` first (components/timeline/dates.ts).
 */
export function formatDate(value: Date | string | number, format: DateFormat = "date"): string {
  const date = value instanceof Date ? value : new Date(value);
  // Intl throws on an invalid date, where toLocaleDateString printed "Invalid Date". One bad value
  // from the API should cost one cell, not the page.
  if (Number.isNaN(date.getTime())) return i18n.t("common.invalidDate");

  const locale = i18n.language;
  const key = `${locale}|${format}`;
  let formatter = formatters.get(key);
  if (!formatter) {
    formatter = new Intl.DateTimeFormat(locale, DATE_FORMATS[format]);
    formatters.set(key, formatter);
  }
  return formatter.format(date);
}

/**
 * The reader's time zone as an IANA name, such as "Europe/Berlin": where "today" is in a search.
 * The browser's, since the app keeps no time zone of its own.
 */
export function readerTimeZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone;
}

const listFormatters = new Map<string, Intl.ListFormat>();

/**
 * Names joined as a list in the app's locale. A hand-written `join(", ")` is English punctuation:
 * German writes "A, B und C", and Japanese uses no commas at all.
 *
 * A "unit" list, which has no "and": in en-US it is exactly `join(", ")`, so moving to this
 * changes nothing an en-US reader sees.
 */
export function formatList(items: readonly string[]): string {
  const locale = i18n.language;
  let formatter = listFormatters.get(locale);
  if (!formatter) {
    formatter = new Intl.ListFormat(locale, { type: "unit", style: "short" });
    listFormatters.set(locale, formatter);
  }
  return formatter.format(items);
}
