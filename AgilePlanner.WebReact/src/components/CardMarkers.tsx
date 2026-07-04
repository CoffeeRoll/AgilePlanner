import { Tooltip } from "@mui/material";
import BlockIcon from "@mui/icons-material/Block";
import FlagIcon from "@mui/icons-material/Flag";
import type { CardDto } from "../types";

/** Flag/blocked marker icons for a card row; renders nothing when the card is unmarked. */
export default function CardMarkers({ card, size = 16 }: { card: CardDto; size?: number }) {
  return (
    <>
      {card.isFlagged && (
        <Tooltip title="Flagged">
          <FlagIcon color="warning" sx={{ fontSize: size }} />
        </Tooltip>
      )}
      {card.isBlocked && (
        <Tooltip title={card.blockedReason ? `Blocked: ${card.blockedReason}` : "Blocked"}>
          <BlockIcon color="error" sx={{ fontSize: size }} />
        </Tooltip>
      )}
    </>
  );
}
