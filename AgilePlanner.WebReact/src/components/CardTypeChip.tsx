import { Chip } from "@mui/material";
import type { SxProps, Theme } from "@mui/material";
import type { CardDto } from "../types";
import { cardTypeColor, cardTypeLabel, isBuiltInCardType } from "../labels";

/** Readable text (black/white) over a hex background, by perceived luminance. */
function readableText(hex: string): string {
  const m = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
  if (!m) return "#fff";
  const n = parseInt(m[1], 16);
  const [r, g, b] = [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  // Rec. 601 luma; > 150 reads as a "light" color that needs dark text.
  return 0.299 * r + 0.587 * g + 0.114 * b > 150 ? "rgba(0,0,0,0.87)" : "#fff";
}

/**
 * The type chip for a card. Built-in types keep the app's semantic palette (unchanged look);
 * custom types render with their own hex color. The label is the enriched `typeName`, so a
 * custom type shows its name rather than a numeric id.
 */
export default function CardTypeChip({
  card,
  sx,
}: {
  card: Pick<CardDto, "type" | "typeName" | "typeColor">;
  sx?: SxProps<Theme>;
}) {
  if (isBuiltInCardType(card.type)) {
    return (
      <Chip
        size="small"
        color={cardTypeColor(card.type)}
        label={card.typeName || cardTypeLabel(card.type)}
        sx={sx}
      />
    );
  }
  return (
    <Chip
      size="small"
      label={card.typeName}
      sx={{ bgcolor: card.typeColor, color: readableText(card.typeColor), ...sx }}
    />
  );
}
