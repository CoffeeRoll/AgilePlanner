/**
 * A card's color, from the one place it is decided: the server (AP-27).
 *
 * Every card arrives with its type's color (`typeColor`), and epics, program epics and milestones
 * may carry one of their own (`color`). A page shows the card's own color when it has one and its
 * type's otherwise, and keeps no default of its own, so a type looks the same on the board, the
 * planning page, the timeline and the program dashboard.
 */
export const cardColor = (card: { color?: string | null; typeColor: string }): string =>
  card.color || card.typeColor;

/** Readable text (black or white) over a hex background, by perceived luminance. */
export function readableText(hex: string): string {
  const m = /^#?([0-9a-f]{6})$/i.exec((hex ?? "").trim());
  if (!m) return "#fff";
  const n = parseInt(m[1], 16);
  const [r, g, b] = [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  // Rec. 601 luma; > 150 reads as a "light" color that needs dark text.
  return 0.299 * r + 0.587 * g + 0.114 * b > 150 ? "rgba(0,0,0,0.87)" : "#fff";
}
