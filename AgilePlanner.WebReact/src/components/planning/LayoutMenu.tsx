import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Button, Divider, ListItemIcon, ListItemText, ListSubheader, Menu, MenuItem } from "@mui/material";
import CheckIcon from "@mui/icons-material/Check";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import ViewWeekIcon from "@mui/icons-material/ViewWeek";

/** A layout the planning page can switch to. */
export interface LayoutChoice {
  key: string;
  name: string;
  group: "preset" | "mine" | "shared";
}

/**
 * The planning page's layout menu (Specs/PlanningLayouts.md, "Choosing a layout"): the presets,
 * the user's own layouts and the project's shared ones, and below them what can be done with the
 * current one.
 */
export default function LayoutMenu({
  choices,
  currentKey,
  changed,
  onChoose,
  actions,
}: {
  choices: LayoutChoice[];
  currentKey: string;
  /** The columns shown differ from the layout's. */
  changed?: boolean;
  onChoose: (key: string) => void;
  /** Menu items after the layouts; each is handed a close function. */
  actions?: (close: () => void) => ReactNode;
}) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const current = choices.find((c) => c.key === currentKey);
  const close = () => setAnchor(null);
  const groups: { group: LayoutChoice["group"]; label: string }[] = [
    { group: "preset", label: t("planning.layouts.presets") },
    { group: "mine", label: t("planning.layouts.mine") },
    { group: "shared", label: t("planning.layouts.shared") },
  ];

  return (
    <>
      <Button
        size="small"
        variant="outlined"
        startIcon={<ViewWeekIcon />}
        endIcon={<ExpandMoreIcon />}
        onClick={(e) => setAnchor(e.currentTarget)}
        aria-label={t("planning.layouts.choose")}
        aria-haspopup="menu"
        sx={{ textTransform: "none" }}
      >
        {current?.name ?? ""}
        {changed ? ` ${t("planning.layouts.changedMark")}` : ""}
      </Button>
      <Menu anchorEl={anchor} open={anchor != null} onClose={close} slotProps={{ paper: { sx: { minWidth: 260, maxHeight: 480 } } }}>
        {groups.flatMap(({ group, label }) => {
          const inGroup = choices.filter((c) => c.group === group);
          if (inGroup.length === 0) return [];
          return [
            <ListSubheader key={`h-${group}`} sx={{ lineHeight: "32px" }}>
              {label}
            </ListSubheader>,
            ...inGroup.map((c) => (
              <MenuItem
                key={c.key}
                selected={c.key === currentKey}
                onClick={() => {
                  close();
                  onChoose(c.key);
                }}
              >
                <ListItemIcon>{c.key === currentKey && <CheckIcon fontSize="small" />}</ListItemIcon>
                <ListItemText>{c.name}</ListItemText>
              </MenuItem>
            )),
          ];
        })}
        {actions && <Divider />}
        {actions?.(close)}
      </Menu>
    </>
  );
}
