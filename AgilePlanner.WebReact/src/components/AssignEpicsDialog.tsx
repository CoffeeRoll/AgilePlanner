import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  ListSubheader,
  Stack,
  Typography,
} from "@mui/material";
import { useAssignCardProgramEpicMutation } from "../store/api";
import type { ProgramTimelineItemDto } from "../types";
import { fmtDay, parseDay } from "./timeline/dates";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

const dayLabel = (d?: string | null) => (d ? fmtDay(parseDay(d)) : null);

/**
 * Bulk assignment of child epics to a Program Epic: every epic on the program timeline is
 * listed (grouped by project) with a checkbox; saving applies the difference - checked
 * epics move under this Program Epic, unchecked ones that were under it are detached.
 * Assignment never moves dates: undated epics inherit the parent's window server-side,
 * out-of-range ones stay put and stand out on the timeline.
 */
export default function AssignEpicsDialog({
  programEpic,
  candidates,
  onClose,
}: {
  programEpic: ProgramTimelineItemDto;
  /** Every child-project epic (and child-program Program Epic) on this program's timeline. */
  candidates: ProgramTimelineItemDto[];
  onClose: () => void;
}) {
  const [assign, { isLoading: saving }] = useAssignCardProgramEpicMutation();
  const { t } = useTranslation();
  const [checked, setChecked] = useState<Set<number>>(
    () => new Set(candidates.filter((c) => c.programEpicId === programEpic.cardId).map((c) => c.cardId)),
  );
  const [error, setError] = useState<string | null>(null);

  const byProject = useMemo(() => {
    const groups = new Map<string, ProgramTimelineItemDto[]>();
    for (const c of candidates) {
      const list = groups.get(c.projectKey) ?? [];
      list.push(c);
      groups.set(c.projectKey, list);
    }
    return [...groups.entries()].sort(([a], [b]) => a.localeCompare(b));
  }, [candidates]);

  const toggle = (id: number) =>
    setChecked((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const changed = candidates.filter((c) => checked.has(c.cardId) !== (c.programEpicId === programEpic.cardId));

  const save = async () => {
    setError(null);
    const results = await Promise.allSettled(
      changed.map((c) =>
        assign({ id: c.cardId, programEpicId: checked.has(c.cardId) ? programEpic.cardId : null }).unwrap(),
      ),
    );
    const failed = results.filter((r) => r.status === "rejected");
    if (failed.length > 0) {
      const first = failed[0] as PromiseRejectedResult;
      setError(
        t("timeline.assign.failed", {
          count: changed.length,
          failed: failed.length,
          reason: apiErrorMessage(first.reason, t("timeline.assign.unknownError")),
        }),
      );
      return;
    }
    onClose();
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {t("timeline.assign.title", { ref: `${programEpic.projectKey}-${programEpic.number}` })}
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            display: "block"
          }}>
          {programEpic.title}
        </Typography>
      </DialogTitle>
      <DialogContent dividers sx={{ p: 0 }}>
        {candidates.length === 0 ? (
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              p: 2.5
            }}>
            {t("timeline.assign.none")}
          </Typography>
        ) : (
          <List dense disablePadding sx={{ maxHeight: 420, overflow: "auto" }}>
            {byProject.map(([projectKey, epics]) => (
              <li key={projectKey}>
                <ul style={{ padding: 0 }}>
                  <ListSubheader sx={{ lineHeight: "32px" }}>{projectKey}</ListSubheader>
                  {epics.map((c) => {
                    const elsewhere = c.programEpicId != null && c.programEpicId !== programEpic.cardId;
                    const range =
                      c.startDate || c.dueDate
                        ? t("timeline.assign.dates", { start: dayLabel(c.startDate) ?? "…", end: dayLabel(c.dueDate) ?? "…" })
                        : t("timeline.assign.unscheduled");
                    return (
                      <ListItem key={c.cardId} disablePadding>
                        <ListItemButton
                          onClick={() => toggle(c.cardId)}
                          disabled={saving}
                          aria-label={t(checked.has(c.cardId) ? "timeline.assign.unassignItem" : "timeline.assign.assignItem", { ref: `${c.projectKey}-${c.number}`, title: c.title })}
                        >
                          <ListItemIcon sx={{ minWidth: 36 }}>
                            <Checkbox edge="start" size="small" checked={checked.has(c.cardId)} tabIndex={-1} disableRipple />
                          </ListItemIcon>
                          <ListItemText
                            primary={
                              <Stack direction="row" spacing={1} sx={{
                                alignItems: "center"
                              }}>
                                <Typography variant="body2" noWrap sx={{ minWidth: 0 }}>
                                  {c.projectKey}-{c.number} · {c.title}
                                </Typography>
                                {elsewhere && <Chip size="small" variant="outlined" label={t("timeline.assign.elsewhere")} />}
                              </Stack>
                            }
                            secondary={range}
                          />
                        </ListItemButton>
                      </ListItem>
                    );
                  })}
                </ul>
              </li>
            ))}
          </List>
        )}
        {error && (
          <Alert severity="error" sx={{ m: 2 }}>
            {error}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" onClick={save} disabled={saving || changed.length === 0}>
          {saving ? t("timeline.assign.saving") : changed.length > 0 ? t("timeline.assign.applyChanges", { count: changed.length }) : t("timeline.assign.apply")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
