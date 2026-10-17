import { useState } from "react";
import { Paper, Typography } from "@mui/material";
import { useTranslation } from "react-i18next";

/** Drop target shown while dragging an epic member: releases the card from its epic. */
export default function RemoveFromEpicStrip({ onDropHere }: { onDropHere: () => void }) {
  const { t } = useTranslation();
  const [over, setOver] = useState(false);
  return (
    <Paper
      variant="outlined"
      onDragOver={(e) => {
        e.preventDefault();
        setOver(true);
      }}
      onDragLeave={() => setOver(false)}
      onDrop={() => {
        setOver(false);
        onDropHere();
      }}
      sx={{
        p: 1,
        textAlign: "center",
        borderStyle: "dashed",
        borderWidth: 2,
        borderColor: over ? "primary.main" : "divider",
        bgcolor: over ? "board.highlight" : "transparent",
      }}
    >
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("planning.removeFromEpic")}
      </Typography>
    </Paper>
  );
}
