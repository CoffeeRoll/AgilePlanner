import { ToggleButton, ToggleButtonGroup } from "@mui/material";
import { useTranslation } from "react-i18next";
import type { Measure } from "../reports";

/** Points vs. tasks switch for progress displays (shared by the Sprints, Epics, and Reports views). */
export default function MeasureToggle({
  value,
  onChange,
}: {
  value: Measure;
  onChange: (m: Measure) => void;
}) {
  const { t } = useTranslation();
  return (
    <ToggleButtonGroup
      size="small"
      exclusive
      value={value}
      onChange={(_, v: Measure | null) => v && onChange(v)}
      aria-label={t("common.measure.label")}
    >
      <ToggleButton value="points" sx={{ px: 1.5, textTransform: "none" }}>
        {t("common.measure.points")}
      </ToggleButton>
      <ToggleButton value="tasks" sx={{ px: 1.5, textTransform: "none" }}>
        {t("common.measure.tasks")}
      </ToggleButton>
    </ToggleButtonGroup>
  );
}
