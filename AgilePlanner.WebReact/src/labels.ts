import { CardType, ProjectType } from "./types";

export function projectTypeLabel(t: ProjectType): string {
  switch (t) {
    case ProjectType.Scrum:
      return "Scrum";
    case ProjectType.Waterfall:
      return "Waterfall";
    case ProjectType.IssueTracker:
      return "Issue tracker";
    case ProjectType.Generic:
      return "Generic";
    case ProjectType.Program:
      return "Program";
    default:
      return "Kanban";
  }
}

export function cardTypeLabel(t: CardType): string {
  switch (t) {
    case CardType.Bug:
      return "Bug";
    case CardType.Story:
      return "Story";
    case CardType.Epic:
      return "Epic";
    case CardType.Feature:
      return "Feature";
    case CardType.ProgramEpic:
      return "Program Epic";
    case CardType.Milestone:
      return "Milestone";
    case CardType.Subtask:
      return "Subtask";
    default:
      return "Task";
  }
}

/** True when the type id is one of the built-in `CardType` values (0..7) rather than a custom
 * type. Custom-type ids are assigned by the database and fall outside the enum. */
export function isBuiltInCardType(type: number): boolean {
  return CardType[type] !== undefined;
}

type ChipColor = "default" | "error" | "success" | "primary" | "info";

export function cardTypeColor(t: CardType): ChipColor {
  switch (t) {
    case CardType.Bug:
      return "error";
    case CardType.Story:
      return "success";
    case CardType.Epic:
      return "primary";
    case CardType.Feature:
      return "info";
    default:
      return "default";
  }
}

/** Jira-style card reference like "AGP-42" (falls back to the raw id for legacy data). */
export function cardRef(c: { projectKey?: string | null; number?: number | null; id: number }): string {
  return c.projectKey && c.number ? `${c.projectKey}-${c.number}` : `#${c.id}`;
}

/** The card's full-editor URL — ref-based ("/cards/AGP-42") when the ref exists, raw id
 * otherwise. The page accepts both forms. */
export function cardPath(c: { projectKey?: string | null; number?: number | null; id: number }): string {
  return `/cards/${c.projectKey && c.number ? `${c.projectKey}-${c.number}` : c.id}`;
}

export function initials(name?: string | null): string {
  if (!name) return "?";
  const parts = name.split(" ").filter(Boolean);
  if (parts.length === 0) return "?";
  if (parts.length === 1) return parts[0][0]!.toUpperCase();
  return (parts[0][0]! + parts[parts.length - 1][0]!).toUpperCase();
}
