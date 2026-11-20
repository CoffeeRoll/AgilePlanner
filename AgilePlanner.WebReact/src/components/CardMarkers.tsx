import { Tooltip } from "@mui/material";
import BlockIcon from "@mui/icons-material/Block";
import FlagIcon from "@mui/icons-material/Flag";
import { useTranslation } from "react-i18next";
import type { CardDto } from "../types";

/**
 * Flag/blocked marker icons for a card row; renders nothing when the card is unmarked. Each icon
 * stands alone, with no text beside it to repeat, so it carries its meaning as its label: an icon
 * left unlabelled is hidden from a screen reader, and the mark would be color and shape only.
 */
export default function CardMarkers({ card, size = 16 }: { card: CardDto; size?: number }) {
  const { t } = useTranslation();
  const blocked = card.blockedReason
    ? t("cards.markers.blockedReason", { reason: card.blockedReason })
    : t("cards.markers.blocked");
  return (
    <>
      {card.isFlagged && (
        <Tooltip title={t("cards.markers.flagged")}>
          <FlagIcon color="warning" titleAccess={t("cards.markers.flagged")} sx={{ fontSize: size }} />
        </Tooltip>
      )}
      {card.isBlocked && (
        <Tooltip title={blocked}>
          <BlockIcon color="error" titleAccess={blocked} sx={{ fontSize: size }} />
        </Tooltip>
      )}
    </>
  );
}
