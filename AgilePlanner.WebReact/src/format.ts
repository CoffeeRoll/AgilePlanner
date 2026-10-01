/** Compact relative time ("2d ago") for list timestamps. */
export function timeAgo(iso: string): string {
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return "just now";
  const units: [number, string][] = [
    [60, "m"],
    [3600, "h"],
    [86400, "d"],
    [2592000, "mo"],
    [31536000, "y"],
  ];
  let value = s;
  let suffix = "s";
  for (let i = units.length - 1; i >= 0; i--) {
    if (s >= units[i][0]) {
      value = s / units[i][0];
      suffix = units[i][1];
      break;
    }
  }
  return `${Math.floor(value)}${suffix} ago`;
}

/** A one-line plain-text description snippet from a markdown body, for browse cards. */
export function snippet(body: string, max = 160): string {
  const text = body.replace(/[#*_`>-]/g, " ").replace(/\s+/g, " ").trim();
  return text.length > max ? `${text.slice(0, max)}...` : text;
}
