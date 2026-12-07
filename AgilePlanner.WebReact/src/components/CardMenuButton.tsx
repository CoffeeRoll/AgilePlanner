import type { MouseEvent } from "react";
import { IconButton, type SxProps, type Theme } from "@mui/material";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import { useTranslation } from "react-i18next";
import { useIsPhone } from "../hooks/useIsPhone";
import type { CardDto } from "../types";

/**
 * The card menu's button, shown on a phone only (Specs/MobileLayout.md D6).
 *
 * The menu opens on right-click, and touch has neither that nor hover. Android turns a long press
 * into one; an iPhone does not, so there the menu could not be opened at all. On a phone every card
 * and row carries this button instead. A desktop keeps right-click as it is (D11).
 *
 * `onOpen` is the menu's own opener (`useCardFlagMenu`), which stops the tap there, so it opens the
 * menu rather than the card. Pass it only where the reader can edit, as the menu opens for nobody
 * else.
 */
export default function CardMenuButton({
  card,
  onOpen,
  sx,
}: {
  card: CardDto;
  onOpen?: (e: MouseEvent, card: CardDto) => void;
  sx?: SxProps<Theme>;
}) {
  const isPhone = useIsPhone();
  const { t } = useTranslation();
  if (!isPhone || !onOpen) return null;
  return (
    <IconButton
      size="small"
      aria-label={t("cards.flagMenu.button", { title: card.title })}
      onClick={(e) => onOpen(e, card)}
      sx={sx}
    >
      <MoreVertIcon fontSize="small" />
    </IconButton>
  );
}
