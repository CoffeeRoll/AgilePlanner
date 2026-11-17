import { CardType, type CardDto, type CardFieldContributorDto, type UpdateCardDto } from "./types";
import { formatMinutes, parseDuration } from "./time";

/** A card chosen in one of the editor's searchable pickers. */
export interface CardOption {
  id: number;
  label: string;
}

/**
 * The card editor's fields, as the form holds them: text where a person types, so that a half
 * typed number or duration is kept as typed.
 *
 * Three functions beside it are the whole of how a card and its form relate: `cardToForm` fills
 * the form, `formIsDirty` says whether it holds anything unsaved, and `formToRequest` turns it
 * into the save. A new field is one line in each, and `cardForm.test.ts` fails when it is in one
 * and not another.
 */
export interface CardForm {
  title: string;
  description: string;
  type: CardType;
  state: string;
  /** A user id, or "" for nobody. */
  assignee: string;
  /** A sprint id as text, or "" for the backlog. */
  sprint: string;
  epic: CardOption | null;
  storyPoints: string;
  programEpicId: string;
  tags: string[];
  /** A duration as typed, e.g. "2h 30m". */
  allocated: string;
  spent: string;
  /** Values of the fields plugins contribute, by plugin key, then field key. */
  pluginFields: Record<string, Record<string, string>>;
  /** yyyy-MM-dd, or "". */
  startDate: string;
  dueDate: string;
  color: string;
  priority: string;
}

/** Types that carry their OWN color; everything else is colored by its type. */
const COLORABLE_TYPES: CardType[] = [CardType.Epic, CardType.ProgramEpic, CardType.Milestone];
export const isColorable = (t: CardType) => COLORABLE_TYPES.includes(t);

/** Flattens a card's plugin-state JSON into editable string values per plugin key. Complex
 * (object/array) hook data is skipped - only scalar field values are editor-managed. */
export function parsePluginState(json?: string | null): Record<string, Record<string, string>> {
  if (!json) return {};
  try {
    const root = JSON.parse(json) as Record<string, unknown>;
    const out: Record<string, Record<string, string>> = {};
    for (const [provider, section] of Object.entries(root)) {
      if (section && typeof section === "object" && !Array.isArray(section)) {
        out[provider] = {};
        for (const [key, value] of Object.entries(section as Record<string, unknown>)) {
          if (typeof value === "string" || typeof value === "number" || typeof value === "boolean") {
            out[provider][key] = String(value);
          }
        }
      }
    }
    return out;
  } catch {
    return {};
  }
}

const text = (n?: number | null) => (n != null ? String(n) : "");
const day = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

/** The form, filled from a card. */
export function cardToForm(card: CardDto): CardForm {
  return {
    title: card.title,
    description: card.description ?? "",
    type: card.type,
    state: card.state,
    assignee: card.assignedUserId ?? "",
    sprint: text(card.sprintId),
    epic: card.epicId != null ? { id: card.epicId, label: card.epicTitle ?? `#${card.epicId}` } : null,
    storyPoints: text(card.storyPoints),
    programEpicId: text(card.programEpicId),
    tags: card.tags ?? [],
    allocated: formatMinutes(card.allocatedMinutes),
    spent: formatMinutes(card.spentMinutes),
    pluginFields: parsePluginState(card.pluginState),
    startDate: day(card.startDate),
    dueDate: day(card.dueDate),
    color: card.color ?? "",
    priority: text(card.priority),
  };
}

/**
 * Whether the form holds anything that saving would change on the card. Comments and links save
 * as soon as they are made, so only these fields count.
 */
export function formIsDirty(form: CardForm, card: CardDto): boolean {
  const saved = cardToForm(card);
  return (
    form.title !== saved.title ||
    form.description !== saved.description ||
    form.type !== saved.type ||
    form.state !== saved.state ||
    form.assignee !== saved.assignee ||
    form.sprint !== saved.sprint ||
    // An epic is in no epic, so a choice made before the type became Epic is not an edit.
    (form.type !== CardType.Epic && (form.epic?.id ?? null) !== (card.epicId ?? null)) ||
    form.storyPoints !== saved.storyPoints ||
    form.programEpicId !== saved.programEpicId ||
    JSON.stringify(form.tags) !== JSON.stringify(saved.tags) ||
    // Durations compare by what they mean, so "90m" over a stored 1h 30m is not an edit.
    (parseDuration(form.allocated) ?? null) !== (card.allocatedMinutes ?? null) ||
    (parseDuration(form.spent) ?? null) !== (card.spentMinutes ?? null) ||
    JSON.stringify(form.pluginFields) !== JSON.stringify(saved.pluginFields) ||
    form.startDate !== saved.startDate ||
    form.dueDate !== saved.dueDate ||
    form.priority !== saved.priority ||
    form.color !== saved.color
  );
}

/** What the save needs that the form does not hold. */
export interface SaveContext {
  /** Whether the card can have a program epic, which depends on its project. */
  showProgramEpic: boolean;
  /** The plugin fields the editor showed for this card's project. */
  cardFields: CardFieldContributorDto[];
}

/**
 * The save, from the form and the card it was filled from.
 *
 * The board, column, lane and place in the order are the card's as it was loaded: the editor
 * does not change them, and `version` makes the server refuse the save if anything else did.
 */
export function formToRequest(form: CardForm, card: CardDto, context: SaveContext): UpdateCardDto {
  const allocated = parseDuration(form.allocated);
  const spent = parseDuration(form.spent);
  return {
    title: form.title.trim() || card.title,
    description: form.description || null,
    type: form.type,
    state: form.state,
    boardId: card.boardId,
    columnId: card.columnId,
    swimlaneId: card.swimlaneId,
    sprintId: form.sprint ? Number(form.sprint) : null,
    epicId: form.type === CardType.Epic ? null : form.epic?.id ?? null,
    // Only epics and milestones keep a color; converting to another type drops it, so the card
    // falls back to its type's.
    color: (isColorable(form.type) && form.color) || null,
    priority: form.priority === "" ? null : Number(form.priority),
    sortOrder: card.sortOrder,
    storyPoints: form.storyPoints === "" ? null : Number(form.storyPoints),
    programEpicId: context.showProgramEpic && form.programEpicId ? Number(form.programEpicId) : null,
    tags: form.tags,
    // A duration that does not parse keeps the stored value rather than clearing it.
    allocatedMinutes: allocated === undefined ? card.allocatedMinutes ?? null : allocated,
    spentMinutes: spent === undefined ? card.spentMinutes ?? null : spent,
    pluginFields:
      context.cardFields.length === 0
        ? undefined
        : Object.fromEntries(
            context.cardFields.map((c) => [
              c.provider,
              Object.fromEntries(c.fields.map((f) => [f.key, form.pluginFields[c.provider]?.[f.key] || null])),
            ]),
          ),
    startDate: form.startDate ? `${form.startDate}T00:00:00Z` : null,
    dueDate: form.dueDate ? `${form.dueDate}T00:00:00Z` : null,
    assignedUserId: form.assignee || null,
    version: card.version,
  };
}
