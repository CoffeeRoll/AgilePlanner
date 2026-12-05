import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  List,
  ListItem,
  ListItemText,
  ListSubheader,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowDownwardIcon from "@mui/icons-material/ArrowDownward";
import ArrowUpwardIcon from "@mui/icons-material/ArrowUpward";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import EditIcon from "@mui/icons-material/Edit";
import GroupAddIcon from "@mui/icons-material/GroupAdd";
import PersonIcon from "@mui/icons-material/Person";
import {
  useDeletePlanningLayoutMutation,
  useSharePlanningLayoutMutation,
  useUpdatePlanningLayoutMutation,
} from "../../store/api";
import type { PlanningLayoutDto } from "../../types";
import ResponsiveDialog from "../ResponsiveDialog";

/**
 * Renames, reorders, deletes and shares the layouts a user can change (Specs/PlanningLayouts.md,
 * "Manage layouts"): their own, and, for a project admin, the ones shared with the project. A
 * shared layout stays its owner's; another admin changes it, a member only sees it.
 */
export default function ManageLayoutsDialog({
  projectId,
  layouts,
  isAdmin,
  onError,
  onClose,
}: {
  projectId: number;
  layouts: PlanningLayoutDto[];
  isAdmin: boolean;
  onError: (e: unknown) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [update] = useUpdatePlanningLayoutMutation();
  const [share] = useSharePlanningLayoutMutation();
  const [remove] = useDeletePlanningLayoutMutation();
  const [renaming, setRenaming] = useState<{ id: number; name: string } | null>(null);
  const [deleting, setDeleting] = useState<number | null>(null);

  const mine = layouts.filter((l) => l.projectId == null);
  const shared = layouts.filter((l) => l.projectId != null);
  // Swaps a layout with its neighbor in its list, by their places.
  const move = (list: PlanningLayoutDto[], index: number, by: -1 | 1) => {
    const a = list[index];
    const b = list[index + by];
    if (!a || !b) return;
    const [aOrder, bOrder] = a.sortOrder === b.sortOrder ? [index + by, index] : [b.sortOrder, a.sortOrder];
    Promise.all([
      update({ id: a.id, body: { sortOrder: aOrder } }).unwrap(),
      update({ id: b.id, body: { sortOrder: bOrder } }).unwrap(),
    ]).catch(onError);
  };

  const row = (layout: PlanningLayoutDto, list: PlanningLayoutDto[], index: number) => {
    const canChange = layout.projectId == null ? layout.isMine : isAdmin;
    if (renaming?.id === layout.id) {
      return (
        <ListItem key={layout.id} disableGutters>
          <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", width: "100%" }}>
            <TextField
              size="small"
              autoFocus
              fullWidth
              value={renaming.name}
              onChange={(e) => setRenaming({ id: layout.id, name: e.target.value })}
              slotProps={{ htmlInput: { maxLength: 80, "aria-label": t("planning.layouts.manage.rename") } }}
            />
            <IconButton
              size="small"
              aria-label={t("common.save")}
              disabled={!renaming.name.trim()}
              onClick={() =>
                update({ id: layout.id, body: { name: renaming.name.trim() } })
                  .unwrap()
                  .then(() => setRenaming(null))
                  .catch(onError)
              }
            >
              <CheckIcon fontSize="small" />
            </IconButton>
            <IconButton size="small" aria-label={t("common.cancel")} onClick={() => setRenaming(null)}>
              <CloseIcon fontSize="small" />
            </IconButton>
          </Stack>
        </ListItem>
      );
    }
    return (
      <ListItem
        key={layout.id}
        disableGutters
        secondaryAction={
          canChange && (
            <Stack direction="row" spacing={0.25}>
              <IconButton size="small" disabled={index === 0} onClick={() => move(list, index, -1)} aria-label={t("planning.layouts.manage.up", { name: layout.name })}>
                <ArrowUpwardIcon fontSize="small" />
              </IconButton>
              <IconButton size="small" disabled={index === list.length - 1} onClick={() => move(list, index, 1)} aria-label={t("planning.layouts.manage.down", { name: layout.name })}>
                <ArrowDownwardIcon fontSize="small" />
              </IconButton>
              <IconButton size="small" onClick={() => setRenaming({ id: layout.id, name: layout.name })} aria-label={t("planning.layouts.manage.rename")}>
                <EditIcon fontSize="small" />
              </IconButton>
              {isAdmin && (
                <Tooltip title={layout.projectId == null ? t("planning.layouts.manage.share") : t("planning.layouts.manage.unshare")}>
                  <IconButton
                    size="small"
                    onClick={() => share({ id: layout.id, projectId: layout.projectId == null ? projectId : null }).unwrap().catch(onError)}
                    aria-label={layout.projectId == null ? t("planning.layouts.manage.share") : t("planning.layouts.manage.unshare")}
                  >
                    {layout.projectId == null ? <GroupAddIcon fontSize="small" /> : <PersonIcon fontSize="small" />}
                  </IconButton>
                </Tooltip>
              )}
              {deleting === layout.id ? (
                <Button size="small" color="error" onClick={() => remove(layout.id).unwrap().then(() => setDeleting(null)).catch(onError)}>
                  {t("planning.layouts.manage.confirmDelete")}
                </Button>
              ) : (
                <IconButton size="small" onClick={() => setDeleting(layout.id)} aria-label={t("planning.layouts.manage.delete", { name: layout.name })}>
                  <DeleteOutlineIcon fontSize="small" />
                </IconButton>
              )}
            </Stack>
          )
        }
      >
        <ListItemText
          primary={layout.name}
          secondary={layout.projectId != null && !layout.isMine ? t("planning.layouts.manage.sharedBySomeoneElse") : undefined}
          sx={{ pr: canChange ? 26 : 0 }}
        />
      </ListItem>
    );
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("planning.layouts.manage.title")}</DialogTitle>
      <DialogContent dividers>
        {layouts.length === 0 && (
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            {t("planning.layouts.manage.none")}
          </Typography>
        )}
        {mine.length > 0 && (
          <List dense subheader={<ListSubheader disableGutters>{t("planning.layouts.mine")}</ListSubheader>}>
            {mine.map((l, i) => row(l, mine, i))}
          </List>
        )}
        {shared.length > 0 && (
          <List dense subheader={<ListSubheader disableGutters>{t("planning.layouts.shared")}</ListSubheader>}>
            {shared.map((l, i) => row(l, shared, i))}
          </List>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("planning.layouts.manage.done")}</Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
