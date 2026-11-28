/**
 * Moves one id to a new index in a list of ids, for reordering a card's checklist.
 *
 * Returns the new order, or null when nothing would change: the id is not in the list, or the
 * index is where it already is or past either end. A caller sends a new order only when there is
 * one, so pressing Alt+Up on the first item does nothing rather than saving the same list.
 */
export function moveItem(ids: readonly number[], id: number, toIndex: number): number[] | null {
  const from = ids.indexOf(id);
  if (from < 0 || toIndex < 0 || toIndex >= ids.length || toIndex === from) return null;
  const order = ids.filter((x) => x !== id);
  order.splice(toIndex, 0, id);
  return order;
}
