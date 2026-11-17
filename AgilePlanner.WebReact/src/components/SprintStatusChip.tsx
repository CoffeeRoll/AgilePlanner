import { Chip } from "@mui/material";
import { useTranslation } from "react-i18next";
import { isCompleted } from "../sprintBrowse";
import type { SprintDto } from "../types";

/** Whether a sprint is active, completed or still planned, as a chip. */
export default function SprintStatusChip({ sprint }: { sprint: SprintDto }) {
  const { t } = useTranslation();
  if (sprint.isActive) return <Chip size="small" color="warning" label={t("sprints.chip.active")} />;
  if (isCompleted(sprint)) return <Chip size="small" label={t("sprints.chip.completed")} />;
  return <Chip size="small" variant="outlined" label={t("sprints.chip.planned")} />;
}
