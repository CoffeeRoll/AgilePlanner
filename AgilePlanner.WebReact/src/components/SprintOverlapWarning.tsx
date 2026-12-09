import { useTranslation } from "react-i18next";
import { Alert, Typography } from "@mui/material";
import type { SprintDto } from "../types";
import { formatDate } from "../format";
import { parseDay } from "./timeline/dates";

/**
 * The open sprints a new one's days overlap, one line each, under a warning. A warning and not an
 * error: several sprints may run at once, but two over the same days are usually a slip
 * (`overlapping` in sprintSchedule.ts). Renders nothing when there is no overlap.
 */
export default function SprintOverlapWarning({ sprints }: { sprints: SprintDto[] }) {
  const { t } = useTranslation();
  if (sprints.length === 0) return null;
  const day = (stored?: string | null) => (stored ? formatDate(parseDay(stored)) : "-");
  return (
    <Alert severity="warning">
      {t("sprints.new.overlaps")}
      {sprints.map((s) => (
        <Typography key={s.id} variant="body2">
          {t("sprints.new.overlap", { name: s.name, start: day(s.startDate), end: day(s.endDate) })}
        </Typography>
      ))}
    </Alert>
  );
}
