import { useEffect, useState, type MouseEvent, type ReactNode } from "react";
import {
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  ListItemIcon,
  Menu,
  MenuItem,
  TextField,
} from "@mui/material";
import BlockIcon from "@mui/icons-material/Block";
import FlagIcon from "@mui/icons-material/Flag";
import LaunchIcon from "@mui/icons-material/Launch";
import { useTranslation } from "react-i18next";
import { useFlagCardMutation, useLazyGetCardQuery } from "../store/api";
import type { CardDto } from "../types";

/** Just the fields the flag/blocked menu needs - so it can also be rebuilt from a row's
 * data attributes when the card object isn't in hand (repositioning while the menu is open). */
type FlagMenuCard = Pick<CardDto, "id" | "isFlagged" | "isBlocked" | "title">;

/**
 * Data attributes to spread onto a card row so the shared menu can identify it under the
 * MUI backdrop (which otherwise swallows a right-click aimed at a different card).
 */
export const cardMenuData = (card: FlagMenuCard) => ({
  "data-cardmenu-id": card.id,
  "data-cardmenu-flagged": card.isFlagged ? "1" : "0",
  "data-cardmenu-blocked": card.isBlocked ? "1" : "0",
  "data-cardmenu-title": card.title,
});

/** Reads the row nearest the cursor, seeing through the (invisible) open-menu backdrop. */
function cardAtPoint(x: number, y: number): FlagMenuCard | null {
  const el = document
    .elementsFromPoint(x, y)
    .find((n) => (n as HTMLElement).dataset?.cardmenuId != null) as HTMLElement | undefined;
  if (!el) return null;
  const d = el.dataset;
  return {
    id: Number(d.cardmenuId),
    isFlagged: d.cardmenuFlagged === "1",
    isBlocked: d.cardmenuBlocked === "1",
    title: d.cardmenuTitle ?? "",
  };
}

interface Options {
  /** Editing gate: the menu simply doesn't open for read-only viewers. */
  canEdit: boolean;
  /** "Open" menu item; omit to hide it (e.g. when there's nothing to open to). */
  onOpen?: (card: CardDto) => void;
  onError?: (e: unknown) => void;
}

/**
 * Shared right-click menu for a card row: add/remove flag and set/clear blocked status
 * (with an optional reason). Attach `openMenu` to a row's `onContextMenu` and spread
 * {@link cardMenuData} onto that row; render the returned `menu` once in the page.
 */
export function useCardFlagMenu({ canEdit, onOpen, onError }: Options): {
  openMenu: (e: MouseEvent, card: CardDto) => void;
  menu: ReactNode;
  /** Whether the menu, or the blocked-reason prompt it leads to, is showing. */
  open: boolean;
} {
  const [flagCard] = useFlagCardMutation();
  const { t } = useTranslation();
  const [fetchCard] = useLazyGetCardQuery();
  const [ctx, setCtx] = useState<{ x: number; y: number; card: FlagMenuCard } | null>(null);
  const [blocking, setBlocking] = useState<{ card: FlagMenuCard; reason: string } | null>(null);

  const run = (p: Promise<unknown>) => p.catch((e) => onError?.(e));

  const openMenu = (e: MouseEvent, card: CardDto) => {
    if (!canEdit) return;
    e.preventDefault();
    e.stopPropagation();
    setCtx({ x: e.clientX, y: e.clientY, card });
  };

  // While the menu is open its backdrop intercepts right-clicks, so the row handlers never
  // fire - the browser would show its native menu on the next right-click. Handle it here:
  // suppress the native menu and move our menu to whatever card is under the cursor.
  useEffect(() => {
    if (!ctx || !canEdit) return;
    const onContextMenu = (e: globalThis.MouseEvent) => {
      e.preventDefault();
      const card = cardAtPoint(e.clientX, e.clientY);
      if (card) setCtx({ x: e.clientX, y: e.clientY, card });
      else setCtx(null); // right-clicked away from any card -> dismiss
    };
    document.addEventListener("contextmenu", onContextMenu, true);
    return () => document.removeEventListener("contextmenu", onContextMenu, true);
  }, [ctx, canEdit]);

  const toggleFlag = () => {
    const c = ctx?.card;
    setCtx(null);
    if (c) void run(flagCard({ id: c.id, body: { isFlagged: !c.isFlagged } }).unwrap());
  };

  const toggleBlocked = () => {
    const c = ctx?.card;
    setCtx(null);
    if (!c) return;
    if (c.isBlocked) void run(flagCard({ id: c.id, body: { isBlocked: false } }).unwrap());
    else setBlocking({ card: c, reason: "" });
  };

  const confirmBlock = () => {
    const b = blocking;
    setBlocking(null);
    if (b) void run(flagCard({ id: b.card.id, body: { isBlocked: true, blockedReason: b.reason.trim() || null } }).unwrap());
  };

  const menu = (
    <>
      <Menu
        open={ctx != null}
        onClose={() => setCtx(null)}
        anchorReference="anchorPosition"
        anchorPosition={ctx ? { top: ctx.y, left: ctx.x } : undefined}
      >
        {onOpen && (
          <MenuItem
            onClick={() => {
              const c = ctx?.card;
              setCtx(null);
              // We may only hold the minimal card (after repositioning), so fetch the full
              // one by id before handing it to the editor.
              if (c) void fetchCard(c.id).unwrap().then(onOpen).catch((e) => onError?.(e));
            }}
          >
            <ListItemIcon>
              <LaunchIcon fontSize="small" />
            </ListItemIcon>
            {t("cards.flagMenu.open")}
          </MenuItem>
        )}
        <MenuItem onClick={toggleFlag}>
          <ListItemIcon>
            <FlagIcon fontSize="small" color="warning" />
          </ListItemIcon>
          {ctx?.card.isFlagged ? t("cards.flagMenu.removeFlag") : t("cards.flagMenu.addFlag")}
        </MenuItem>
        <MenuItem onClick={toggleBlocked}>
          <ListItemIcon>
            <BlockIcon fontSize="small" color="error" />
          </ListItemIcon>
          {ctx?.card.isBlocked ? t("cards.flagMenu.unblock") : t("cards.flagMenu.block")}
        </MenuItem>
      </Menu>

      {blocking && (
        <Dialog open onClose={() => setBlocking(null)} fullWidth maxWidth="xs">
          <DialogTitle>{t("cards.flagMenu.blockTitle", { title: blocking.card.title })}</DialogTitle>
          <DialogContent>
            <TextField
              autoFocus
              fullWidth
              multiline
              label={t("cards.flagMenu.reason")}
              placeholder={t("cards.flagMenu.reasonPlaceholder")}
              value={blocking.reason}
              onChange={(e) => setBlocking({ ...blocking, reason: e.target.value })}
              sx={{ mt: 1 }}
            />
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setBlocking(null)}>{t("common.cancel")}</Button>
            <Button variant="contained" color="error" startIcon={<BlockIcon />} onClick={confirmBlock}>
              {t("cards.flagMenu.confirmBlock")}
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </>
  );

  return { openMenu, menu, open: ctx !== null || blocking !== null };
}
