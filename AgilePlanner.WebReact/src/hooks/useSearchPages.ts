import { useCallback, useMemo, useState } from "react";
import type { CardDto } from "../types";

interface Loaded {
  key: string;
  total: number;
  pages: Record<number, CardDto[]>;
}

/**
 * Search results loaded a page at a time, for "Show more".
 *
 * Pages are kept by offset rather than appended: a refetch of a page already held, which any card
 * change triggers, overwrites it instead of duplicating its rows. A new `key` (a different search)
 * starts over from the first page, adjusted while rendering so that no frame shows the old rows
 * under the new search. The total is kept with the pages, so it stays on screen while the next
 * one loads.
 *
 * The caller runs the query at `offset` and hands each page it gets to `receive`.
 */
export function useSearchPages(key: string) {
  const [offset, setOffset] = useState(0);
  const [loaded, setLoaded] = useState<Loaded>({ key, total: 0, pages: {} });
  const [current, setCurrent] = useState(key);
  if (current !== key) {
    setCurrent(key);
    setOffset(0);
    setLoaded({ key, total: 0, pages: {} });
  }

  const receive = useCallback(
    (page: { total: number; items: CardDto[] }) =>
      setLoaded((prev) =>
        prev.key === key
          ? { key, total: page.total, pages: { ...prev.pages, [offset]: page.items } }
          : { key, total: page.total, pages: { [offset]: page.items } },
      ),
    [key, offset],
  );

  const results = useMemo(
    () =>
      Object.keys(loaded.pages)
        .map(Number)
        .sort((a, b) => a - b)
        .flatMap((o) => loaded.pages[o]),
    [loaded],
  );

  return { offset, results, total: loaded.total, receive, showMore: () => setOffset(results.length) };
}
