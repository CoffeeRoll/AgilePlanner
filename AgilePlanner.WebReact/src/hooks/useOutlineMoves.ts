import { useState, type DragEvent } from "react";
import { useTranslation } from "react-i18next";
import { useAssignCardParentMutation } from "../store/api";
import type { CardDto, CardTypeDefinitionDto } from "../types";
import { canParent } from "../hierarchy";
import { dragSource } from "../pointerDrag";
import { apiErrorMessage } from "../apiError";
import { ancestorsOf } from "../containerOutline";

/** What the outline says after a move or a failure; a move can be undone. */
export interface OutlineNotice {
  /** New for every notice, so each one is shown afresh, with its own time on screen. */
  id: number;
  text: string;
  undo?: () => void;
}

/**
 * Nesting by drag on the Containers page's outline (Specs/SprintAndContainerPages.md, "Nesting by
 * drag"), and the move a phone makes instead from "Move to...".
 *
 * - A row is dragged with the planning page's pointer drag, and dropped on a container row, never
 *   between rows: the order is the sort's (decision S4).
 * - A container takes what the one rule lets it hold (hierarchy.ts), as on the planning page, and
 *   never itself or a container above it. Rows that would refuse the dragged one say so by dimming.
 * - "Out of its container" is a drop on the strip the outline shows while a row that has one is
 *   dragged. A parent in a program above is not on this page, so a row in one cannot leave it here.
 * - A move opens the container it went into, and the notice after it offers to undo it.
 */
export function useOutlineMoves({
  containers,
  cardTypes,
  open,
  setOpen,
}: {
  containers: readonly CardDto[];
  cardTypes: readonly CardTypeDefinitionDto[];
  open: ReadonlySet<number>;
  setOpen: (next: ReadonlySet<number>) => void;
}) {
  const { t } = useTranslation();
  const [assignCardParent] = useAssignCardParentMutation();
  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [over, setOver] = useState<number | "out" | null>(null);
  const [notice, setNoticeState] = useState<OutlineNotice | null>(null);
  const setNotice = (next: Omit<OutlineNotice, "id">) => setNoticeState({ ...next, id: Date.now() });

  const typeOf = (c: CardDto) => cardTypes.find((x) => x.type === c.type);
  const byId = new Map(containers.map((c) => [c.id, c]));
  const fail = (e: unknown) => setNotice({ text: apiErrorMessage(e) });

  const mayJoin = (card: CardDto, into: CardDto) => {
    const child = typeOf(card);
    const parent = typeOf(into);
    return (
      card.id !== into.id &&
      !ancestorsOf([into.id], containers).has(card.id) &&
      !!child &&
      !!parent &&
      canParent(child, parent, "SameProject")
    );
  };
  const mayLeave = (card: CardDto) => card.parentId != null && byId.has(card.parentId);

  const move = (card: CardDto, to: number | null) => {
    const from = card.parentId ?? null;
    if (from === to) return;
    const into = to == null ? undefined : byId.get(to);
    assignCardParent({ id: card.id, parentId: to })
      .unwrap()
      .then(() => {
        if (to != null) setOpen(new Set([...open, to, ...ancestorsOf([to], containers)]));
        setNotice({
          text: into
            ? t("epics.outline.movedInto", { title: card.title, into: into.title })
            : t("epics.outline.movedOut", { title: card.title }),
          undo: () => void assignCardParent({ id: card.id, parentId: from }).unwrap().catch(fail),
        });
      })
      .catch(fail);
  };

  const end = () => {
    setDragged(null);
    setOver(null);
  };
  const drop = (to: number | null) => (e: DragEvent) => {
    e.preventDefault();
    const card = dragged;
    end();
    if (card) move(card, to);
  };
  const target = (key: number | "out", accepts: boolean, to: number | null) => ({
    onDragOver: (e: DragEvent) => {
      if (!accepts) return;
      e.preventDefault();
      if (over !== key) setOver(key);
    },
    onDragLeave: () => {
      if (over === key) setOver(null);
    },
    onDrop: drop(to),
  });

  return {
    dragged,
    over,
    notice,
    clearNotice: () => setNoticeState(null),
    move,
    mayLeave,
    /** Props that let a row be dragged, when `enabled`. */
    source: (card: CardDto, enabled: boolean) =>
      dragSource(enabled, { onStart: () => setDragged(card), onEnd: end }),
    /** Whether the dragged row may be dropped on this container. */
    accepts: (card: CardDto) => dragged != null && mayJoin(dragged, card),
    /** Props for a container row that takes a drop. */
    containerTarget: (card: CardDto) => target(card.id, dragged != null && mayJoin(dragged, card), card.id),
    /** Props for the strip that takes a row out of its container. */
    outTarget: () => target("out", dragged != null && mayLeave(dragged), null),
    typeOf,
  };
}
