import { i18n } from "./i18n";
import { CardType, ProjectType } from "./types";

// These run outside React, so they translate through the instance. They are called while
// rendering, so the locale they use is the active one.

/**
 * A card type's or level's name as shown: its translation while it is a seeded one nobody has
 * renamed (the server sends its key), and otherwise the name it is stored under.
 */
export function seededName(name: string, nameKey?: string | null): string {
  return nameKey && i18n.exists(nameKey) ? String(i18n.t(nameKey as never)) : name;
}

export function projectTypeLabel(type: ProjectType): string {
  switch (type) {
    case ProjectType.Scrum:
      return i18n.t("projects.types.scrum.title");
    case ProjectType.Waterfall:
      return i18n.t("projects.types.waterfall.title");
    case ProjectType.IssueTracker:
      return i18n.t("projects.types.issueTracker.title");
    case ProjectType.Generic:
      return i18n.t("projects.types.generic.title");
    case ProjectType.Program:
      return i18n.t("projects.types.program.title");
    default:
      return i18n.t("projects.types.kanban.title");
  }
}

export function cardTypeLabel(type: CardType): string {
  switch (type) {
    case CardType.Bug:
      return i18n.t("cards.types.bug");
    case CardType.Story:
      return i18n.t("cards.types.story");
    case CardType.Epic:
      return i18n.t("cards.types.epic");
    case CardType.Feature:
      return i18n.t("cards.types.feature");
    case CardType.ProgramEpic:
      return i18n.t("cards.types.programEpic");
    case CardType.Milestone:
      return i18n.t("cards.types.milestone");
    case CardType.Subtask:
      return i18n.t("cards.types.subtask");
    default:
      return i18n.t("cards.types.task");
  }
}

/** True when the type id is one of the built-in `CardType` values (0..7) rather than a custom
 * type. Custom-type ids are assigned by the database and fall outside the enum. */
export function isBuiltInCardType(type: number): boolean {
  return CardType[type] !== undefined;
}

/** Jira-style card reference like "AGP-42" (falls back to the raw id for legacy data). */
export function cardRef(c: { projectKey?: string | null; number?: number | null; id: number }): string {
  return c.projectKey && c.number ? `${c.projectKey}-${c.number}` : `#${c.id}`;
}

/** The card's full-editor URL - ref-based ("/cards/AGP-42") when the ref exists, raw id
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
