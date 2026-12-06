import { Fragment } from "react";
import {
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  ListSubheader,
  Typography,
} from "@mui/material";
import CheckIcon from "@mui/icons-material/Check";
import { useTranslation } from "react-i18next";
import { cardRef } from "../labels";
import type { MoveDestination, MoveGroup } from "../moveTargets";
import type { CardDto } from "../types";
import ResponsiveDialog from "./ResponsiveDialog";

const keyOf = (d: MoveDestination) =>
  `${d.kind}:${d.kind === "column" ? d.columnId : d.kind === "sprint" ? (d.sprintId ?? "none") : (d.parentId ?? "none")}`;

/**
 * "Move to...": the places a card can go from where it was opened, as a list to tap
 * (Specs/MobileLayout.md D6). What the list holds is moveTargets.ts, and the move itself is the
 * caller's, made the way a drop on that surface makes it.
 *
 * The card's own place is listed, ticked, so the reader sees where it sits, but cannot be picked;
 * nor can a column a hard WIP limit has closed, which says why. When nothing can be picked, the
 * dialog says so under what it lists.
 */
export default function MoveToDialog({
  card,
  groups,
  onPick,
  onClose,
}: {
  card: CardDto;
  groups: MoveGroup[];
  onPick: (destination: MoveDestination) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const shown = groups.filter((g) => g.targets.length > 0);
  const pickable = shown.some((g) => g.targets.some((target) => !target.current && !target.full));
  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("cards.move.title", { ref: cardRef(card) })}</DialogTitle>
      <DialogContent dividers sx={{ p: 0 }}>
        {shown.length > 0 && (
          <List disablePadding>
            {shown.map((group, i) => (
              <Fragment key={`${i}:${group.title}`}>
                {group.title && <ListSubheader>{group.title}</ListSubheader>}
                {group.targets.map((target) => (
                  <ListItemButton
                    key={keyOf(target.destination)}
                    disabled={target.current || target.full}
                    onClick={() => onPick(target.destination)}
                  >
                    <ListItemIcon>{target.current && <CheckIcon fontSize="small" />}</ListItemIcon>
                    <ListItemText
                      primary={target.label}
                      secondary={target.current ? t("cards.move.here") : target.full ? t("cards.move.full") : target.detail}
                    />
                  </ListItemButton>
                ))}
              </Fragment>
            ))}
          </List>
        )}
        {!pickable && <Typography sx={{ p: 2, color: "text.secondary" }}>{t("cards.move.nowhere")}</Typography>}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
