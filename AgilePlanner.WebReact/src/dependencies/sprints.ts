/**
 * A name for the sprint after these: the newest one's name with its last number counted up
 * ("Sprint 15" to "Sprint 16", "S09" to "S10"), or empty when that name does not end in a number.
 */
export function nextSprintName(sprints: readonly { id: number; name: string }[]): string {
  const newest = sprints.reduce<{ id: number; name: string } | null>((found, s) => (!found || s.id > found.id ? s : found), null);
  const match = newest?.name.trim().match(/^(.*?)(\d+)$/);
  if (!match) return "";
  return `${match[1]}${String(Number(match[2]) + 1).padStart(match[2].length, "0")}`;
}
