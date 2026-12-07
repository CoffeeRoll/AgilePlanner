import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Autocomplete,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Menu,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import type { DependencyCardDto } from "../../types";
import type { RelationOption } from "../../dependencies/describe";
import ResponsiveDialog from "../ResponsiveDialog";

/** Which way two cards are linked, asked when a row is dropped onto a card. */
export function RelationMenu({
  anchor,
  first,
  second,
  options,
  onPick,
  onClose,
}: {
  anchor: { top: number; left: number } | null;
  first: string;
  second: string;
  options: readonly RelationOption[];
  onPick: (option: RelationOption) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Menu open={!!anchor} onClose={onClose} anchorReference="anchorPosition" anchorPosition={anchor ?? undefined}>
      <MenuItem disabled>
        <Typography variant="caption">{t("dependencies.link.whichWay")}</Typography>
      </MenuItem>
      {options.map((option) => (
        <MenuItem key={option.key} onClick={() => onPick(option)}>
          {t("dependencies.link.reads", { source: first, relation: option.label.toLowerCase(), target: second })}
        </MenuItem>
      ))}
    </Menu>
  );
}

/** The keyboard way to link: a card, then a relation. */
export function LinkToDialog({
  from,
  candidates,
  options,
  onSubmit,
  onClose,
}: {
  from: DependencyCardDto | null;
  candidates: readonly DependencyCardDto[];
  options: readonly RelationOption[];
  onSubmit: (toId: number, optionKey: string) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [to, setTo] = useState<DependencyCardDto | null>(null);
  // Link types may still be loading when the dialog mounts: until one is picked, the first counts.
  const [picked, setPicked] = useState("");
  const relation = picked || options[0]?.key || "";
  const close = () => {
    setTo(null);
    onClose();
  };
  return (
    <ResponsiveDialog open={!!from} onClose={close} fullWidth maxWidth="sm">
      <DialogTitle>{t("dependencies.linkTo.title", { ref: from?.ref ?? "" })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            select
            size="small"
            label={t("dependencies.linkTo.relation")}
            value={relation}
            onChange={(e) => setPicked(e.target.value)}
          >
            {options.map((option) => (
              <MenuItem key={option.key} value={option.key}>
                {option.label}
              </MenuItem>
            ))}
          </TextField>
          <Autocomplete
            size="small"
            autoHighlight
            options={candidates.filter((c) => c.id !== from?.id) as DependencyCardDto[]}
            value={to}
            onChange={(_, value) => setTo(value)}
            getOptionLabel={(c) => `${c.ref} ${c.title}`}
            isOptionEqualToValue={(a, b) => a.id === b.id}
            renderInput={(params) => <TextField {...params} autoFocus label={t("dependencies.linkTo.card")} />}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{t("common.cancel")}</Button>
        <Button
          variant="contained"
          disabled={!to || !relation}
          onClick={() => {
            if (!to) return;
            onSubmit(to.id, relation);
            close();
          }}
        >
          {t("dependencies.linkTo.submit")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}

/** Asked before a link closes a loop of order links (decision G5). */
export function LoopDialog({ cycle, onCancel, onConfirm }: { cycle: string | null; onCancel: () => void; onConfirm: () => void }) {
  const { t } = useTranslation();
  // MUI's own Dialog, not ResponsiveDialog: this is a confirmation, so it stays a floating card on a
  // phone like ResponsiveDialog's xs ones. Sizing it xs instead would narrow it on a desktop, which
  // the mobile work leaves as it is (Specs/MobileLayout.md D11).
  return (
    <Dialog open={!!cycle} onClose={onCancel}>
      <DialogTitle>{t("dependencies.loop.title")}</DialogTitle>
      <DialogContent>
        <Typography sx={{ fontWeight: 600, mb: 1 }}>{cycle}</Typography>
        <Typography variant="body2">{t("dependencies.loop.body")}</Typography>
      </DialogContent>
      <DialogActions>
        <Button onClick={onCancel}>{t("common.cancel")}</Button>
        <Button color="error" variant="contained" onClick={onConfirm}>
          {t("dependencies.loop.confirm")}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
