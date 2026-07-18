/** CSV export shared by the report pages. */

export type CsvValue = string | number | boolean | null | undefined;

/** RFC-4180-style escaping: quote when a value contains a comma, quote, or newline. */
export function toCsv(rows: CsvValue[][]): string {
  const esc = (v: CsvValue): string => {
    const s = v == null ? "" : String(v);
    return /[",\n\r]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  };
  return rows.map((r) => r.map(esc).join(",")).join("\r\n");
}

/** Triggers a client-side download. The BOM keeps Excel reading UTF-8 correctly. */
export function downloadCsv(filename: string, rows: CsvValue[][]): void {
  const blob = new Blob(["﻿" + toCsv(rows)], { type: "text/csv;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}
