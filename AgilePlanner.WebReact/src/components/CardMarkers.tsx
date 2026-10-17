import { Tooltip } from "@mui/material";
import BlockIcon from "@mui/icons-material/Block";
import FlagIcon from "@mui/icons-material/Flag";
import { useTranslation } from "react-i18next";
import type { CardDto } from "../types";

/** Flag/blocked marker icons for a card row; renders nothing when the card is unmarked. */
export default function CardMarkers({ card, size = 16 }: { card: CardDto; size?: number }) {
  const { t } = useTranslation();
  return (
    <>
      {card.isFlagged && (
        <Tooltip title={t("cards.markers.flagged")}>
          <FlagIcon color="warning" sx={{ fontSize: size }} />
        </Tooltip>
      )}
      {card.isBlocked && (
        <Tooltip title={card.blockedReason ? t("cards.markers.blockedReason", { reason: card.blockedReason }) : t("cards.markers.blocked")}>
          <BlockIcon color="error" sx={{ fontSize: size }} />
        </Tooltip>
      )}
    </>
  );
}
