import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, Divider, IconButton, ListSubheader, Menu, MenuItem, Tooltip } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import { columnKey, type ColumnSpec } from "../../planningLayouts";

/** A column a layout could show, and whether another column already shows it. */
export interface ColumnOption {
  spec: ColumnSpec;
  label: string;
  shown: boolean;
}

function ShowItems({ options, current, onShow }: { options: ColumnOption[]; current?: ColumnSpec; onShow: (spec: ColumnSpec) => void }) {
  return options.map((o) => {
    const isCurrent = current != null && columnKey(o.spec) === columnKey(current);
    return (
      <MenuItem key={columnKey(o.spec)} selected={isCurrent} disabled={o.shown && !isCurrent} onClick={() => onShow(o.spec)}>
        {o.label}
      </MenuItem>
    );
  });
}

/**
 * A column header's menu (Specs/PlanningLayouts.md, "Changing columns"): what the column shows,
 * and moving or removing it. Changes apply at once; the page offers to save them.
 */
export function ColumnMenu({
  label,
  options,
  current,
  canMoveLeft,
  canMoveRight,
  canRemove,
  onShow,
  onMoveLeft,
  onMoveRight,
  onRemove,
}: {
  /** The column's name, for the button's accessible name. */
  label: string;
  options: ColumnOption[];
  current: ColumnSpec;
  canMoveLeft: boolean;
  canMoveRight: boolean;
  canRemove: boolean;
  onShow: (spec: ColumnSpec) => void;
  onMoveLeft: () => void;
  onMoveRight: () => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const close = () => setAnchor(null);
  const run = (action: () => void) => () => {
    close();
    action();
  };
  return (
    <>
      <Tooltip title={t("planning.columns.menu", { column: label })}>
        <IconButton size="small" onClick={(e) => setAnchor(e.currentTarget)} aria-label={t("planning.columns.menu", { column: label })}>
          <MoreVertIcon fontSize="small" />
        </IconButton>
      </Tooltip>
      <Menu anchorEl={anchor} open={anchor != null} onClose={close}>
        <ListSubheader sx={{ lineHeight: "32px" }}>{t("planning.columns.show")}</ListSubheader>
        <ShowItems options={options} current={current} onShow={(spec) => run(() => onShow(spec))()} />
        <Divider />
        <MenuItem disabled={!canMoveLeft} onClick={run(onMoveLeft)}>
          {t("planning.columns.moveLeft")}
        </MenuItem>
        <MenuItem disabled={!canMoveRight} onClick={run(onMoveRight)}>
          {t("planning.columns.moveRight")}
        </MenuItem>
        {canRemove && <MenuItem onClick={run(onRemove)}>{t("planning.columns.remove")}</MenuItem>}
      </Menu>
    </>
  );
}

/** The strip at the right of a layout with room for another column. */
export function AddColumnButton({ options, onAdd }: { options: ColumnOption[]; onAdd: (spec: ColumnSpec) => void }) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const free = options.filter((o) => !o.shown);
  if (free.length === 0) return null;
  return (
    <>
      <Button
        variant="outlined"
        startIcon={<AddIcon />}
        onClick={(e) => setAnchor(e.currentTarget)}
        sx={{ borderStyle: "dashed", alignSelf: "start", textTransform: "none", whiteSpace: "nowrap" }}
      >
        {t("planning.columns.add")}
      </Button>
      <Menu anchorEl={anchor} open={anchor != null} onClose={() => setAnchor(null)}>
        <ListSubheader sx={{ lineHeight: "32px" }}>{t("planning.columns.show")}</ListSubheader>
        {free.map((o) => (
          <MenuItem
            key={columnKey(o.spec)}
            onClick={() => {
              setAnchor(null);
              onAdd(o.spec);
            }}
          >
            {o.label}
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
