import type { CardDto } from "./types";

/**
 * What a card is, by its type's level rather than by which type it is (Specs/CardHierarchy.md):
 * work goes on boards and into sprints, a container holds cards of lower levels, a marker is a
 * single date on the timeline. Every card carries these from the server, so a custom type answers
 * the same way a built-in does. Exported to plugins through the SDK, so they need not compare
 * `card.type` against a list of types.
 */
type Kinded = Pick<CardDto, "schedulable" | "canContainChildren" | "timelineMarker">;

/** Work: on boards and in sprints. */
export const isWorkItem = (card: Kinded): boolean => card.schedulable;

/** A container: holds cards of the levels below its own. */
export const isContainer = (card: Kinded): boolean => card.canContainChildren;

/** A single-date marker on the timeline, holding nothing. */
export const isMarker = (card: Kinded): boolean => card.timelineMarker;
