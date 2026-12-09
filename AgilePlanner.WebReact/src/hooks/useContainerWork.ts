import { useEffect, useState } from "react";
import { shallowEqual, useDispatch, useSelector } from "react-redux";
import { cardsApi } from "../store/endpoints/cards";
import { useGetProjectCardsQuery } from "../store/api";
import type { AppDispatch, RootState } from "../store/store";
import type { CardDto } from "../types";

/**
 * The work inside the outline's open containers (Specs/SprintAndContainerPages.md, "Work loads
 * when it is first shown"), as `workOf(containerId)`: the container's own work in order, or
 * undefined while it loads.
 *
 * - Each container opened is asked for once, with the container page's query, and stays asked
 *   for while the page is open, so closing and opening it again asks for nothing.
 * - Once `everything` is set, because the depth control opened every level, the project's cards
 *   come in one request, as on the timeline, rather than one request per container. They serve
 *   every container from then on.
 */
export function useContainerWork(projectId: number, openIds: readonly number[], everything: boolean) {
  const dispatch = useDispatch<AppDispatch>();
  const [wantAll, setWantAll] = useState(everything);
  if (everything && !wantAll) setWantAll(true);
  const { data: allCards } = useGetProjectCardsQuery(projectId, { skip: !wantAll });

  // Only ever grows while the page is open: see above.
  const [asked, setAsked] = useState<readonly number[]>([]);
  const missing = openIds.filter((id) => !asked.includes(id));
  if (missing.length > 0) setAsked([...asked, ...missing]);

  useEffect(() => {
    if (wantAll) return;
    const subscriptions = asked.map((epicId) => dispatch(cardsApi.endpoints.getEpicItems.initiate({ projectId, epicId })));
    return () => subscriptions.forEach((s) => s.unsubscribe());
  }, [dispatch, projectId, asked, wantAll]);

  const lists = useSelector(
    (state: RootState) => asked.map((epicId) => cardsApi.endpoints.getEpicItems.select({ projectId, epicId })(state).data),
    shallowEqual,
  );

  return (containerId: number): readonly CardDto[] | undefined => {
    // Work as the server counts it: the work level, which leaves markers out.
    if (allCards) return allCards.filter((c) => c.parentId === containerId && c.levelRank === 0);
    const at = asked.indexOf(containerId);
    return at < 0 ? undefined : lists[at];
  };
}
