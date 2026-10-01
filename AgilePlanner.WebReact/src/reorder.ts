/**
 * Moving one item of a list to another item's place, for drag-and-drop ordering.
 *
 * Its own module because the arithmetic is asymmetric and quietly wrong in one direction if you
 * get it slightly off. Removing the dragged item first shifts every later index down by one, so
 * "insert at the destination index" means something different dragging DOWN than dragging UP, and
 * the off-by-one only shows in one of them. Doing the removal before reading the destination makes
 * both directions the same operation.
 */

/**
 * The list after moving the item at `from` into the position currently held by `to`.
 *
 * Returns the list unchanged when the move is a no-op or either index is outside it, so a stale
 * drag cannot reorder anything.
 *
 * Indices rather than ids, because not every list has ids: the partner-apps menu is stored as one
 * JSON array whose order IS its order, so position is the only handle an entry has.
 */
export function moveByIndex<T>(items: readonly T[], from: number, to: number): T[] {
  if (
    from === to ||
    from < 0 ||
    to < 0 ||
    from >= items.length ||
    to >= items.length
  ) {
    return [...items];
  }
  const next = [...items];
  const [moved] = next.splice(from, 1);
  next.splice(to, 0, moved);
  return next;
}
