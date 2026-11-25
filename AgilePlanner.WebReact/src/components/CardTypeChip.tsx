import { Chip } from "@mui/material";
import type { SxProps, Theme } from "@mui/material";
import type { CardDto } from "../types";
import { cardTypeLabel, seededName } from "../labels";
import { readableText } from "../cardColors";

/**
 * The type chip for a card, in its type's color as the server sends it, built-in or custom, so a
 * type reads the same on every page. The label is the enriched `typeName` (or its translation for
 * a seeded type), so a custom type shows its name rather than a numeric id.
 */
export default function CardTypeChip({
  card,
  sx,
}: {
  card: Pick<CardDto, "type" | "typeName" | "typeColor"> & Partial<Pick<CardDto, "typeNameKey">>;
  sx?: SxProps<Theme>;
}) {
  return (
    <Chip
      size="small"
      label={card.typeName ? seededName(card.typeName, card.typeNameKey) : cardTypeLabel(card.type)}
      sx={{ bgcolor: card.typeColor, color: readableText(card.typeColor), ...sx }}
    />
  );
}
