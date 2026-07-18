import { ToggleButton, ToggleButtonGroup } from "@mui/material";
import type { Measure } from "../reports";

/** Points vs. tasks switch for progress displays (shared by the Sprints, Epics, and Reports views). */
export default function MeasureToggle({
  value,
  onChange,
}: {
  value: Measure;
  onChange: (m: Measure) => void;
}) {
  return (
    <ToggleButtonGroup
      size="small"
      exclusive
      value={value}
      onChange={(_, v: Measure | null) => v && onChange(v)}
      aria-label="Progress measure"
    >
      <ToggleButton value="points" sx={{ px: 1.5, textTransform: "none" }}>
        Points
      </ToggleButton>
      <ToggleButton value="tasks" sx={{ px: 1.5, textTransform: "none" }}>
        Tasks
      </ToggleButton>
    </ToggleButtonGroup>
  );
}
