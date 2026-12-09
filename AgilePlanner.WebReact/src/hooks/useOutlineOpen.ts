import { useState } from "react";
import { prefKeys } from "../prefs";
import { readJsonPref, writeJsonPref } from "../storage";
import { useAdjustOnChange } from "./useAdjustOnChange";

/** The open containers stored for a project. Whatever JSON is there, only an array of numbers counts. */
const stored = (projectId: number): Set<number> => {
  const raw = readJsonPref<unknown>(prefKeys.containersOpen(projectId), null);
  return new Set(Array.isArray(raw) ? raw.filter((id): id is number => typeof id === "number") : []);
};

/**
 * Which containers the outline has open, remembered per project in this browser as the timeline
 * remembers its own (Specs/SprintAndContainerPages.md, "Opening and closing rows"). A first visit
 * has none open, so a big project reads as a summary.
 */
export function useOutlineOpen(projectId: number) {
  const [open, setOpenState] = useState<ReadonlySet<number>>(() => stored(projectId));
  useAdjustOnChange([projectId], () => setOpenState(stored(projectId)));

  const setOpen = (next: ReadonlySet<number>) => {
    setOpenState(next);
    writeJsonPref(prefKeys.containersOpen(projectId), [...next]);
  };
  const toggle = (id: number, to = !open.has(id)) => {
    if (to === open.has(id)) return;
    const next = new Set(open);
    if (to) next.add(id);
    else next.delete(id);
    setOpen(next);
  };

  return { open, setOpen, toggle };
}
