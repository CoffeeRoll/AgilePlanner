import { Stack, Tooltip, Typography } from "@mui/material";
import ChecklistIcon from "@mui/icons-material/Checklist";
import { useTranslation } from "react-i18next";
import type { CardDto } from "../types";

/**
 * How much of a card's checklist is done, as "2/5" beside an icon, for card rows and board cards.
 * Green once everything is ticked off; nothing at all for a card with no checklist.
 *
 * The count is written out, so the color only repeats what the text already says.
 */
export default function ChecklistBadge({ card }: { card: CardDto }) {
  const { t } = useTranslation();
  if (card.checklistTotal === 0) return null;
  const complete = card.checklistDone === card.checklistTotal;
  const label = t("cards.checklist.badge", { done: card.checklistDone, total: card.checklistTotal });
  return (
    <Tooltip title={label}>
      <Stack
        direction="row"
        spacing={0.25}
        role="img"
        aria-label={label}
        sx={{ alignItems: "center", color: complete ? "success.main" : "text.secondary" }}
      >
        <ChecklistIcon sx={{ fontSize: 16 }} />
        <Typography variant="caption" sx={{ color: "inherit", whiteSpace: "nowrap" }}>
          {card.checklistDone}/{card.checklistTotal}
        </Typography>
      </Stack>
    </Tooltip>
  );
}
