import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, Checkbox, Divider, ListItemIcon, ListItemText, ListSubheader, Menu, MenuItem } from "@mui/material";
import ViewColumnIcon from "@mui/icons-material/ViewColumn";
import { columnLabel, type SearchColumn } from "../../searchColumns";
import { pluginHeading } from "../../searchLabels";

interface Props {
  /** Every column there is to choose, core ones first. */
  available: SearchColumn[];
  /** The keys chosen, which can name a column not offered right now. */
  keys: string[];
  onChange: (keys: string[]) => void;
  onReset: () => void;
}

/**
 * Which columns the results show (Specs/AdvancedSearch.md D8). The ref and title always are. A
 * plugin's fields are listed under its name.
 */
export default function SearchColumnsMenu({ available, keys, onChange, onReset }: Props) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);

  const toggle = (key: string) =>
    onChange(keys.includes(key) ? keys.filter((k) => k !== key) : [...keys, key]);

  return (
    <>
      <Button
        size="small"
        startIcon={<ViewColumnIcon />}
        aria-haspopup="menu"
        aria-expanded={!!anchor}
        onClick={(e) => setAnchor(e.currentTarget)}
      >
        {t("search.columnsMenu.button")}
      </Button>
      <Menu anchorEl={anchor} open={!!anchor} onClose={() => setAnchor(null)}>
        {available.flatMap((c, i) => {
          const provider = c.field?.plugin;
          const startsGroup = provider && available[i - 1]?.field?.plugin?.provider !== provider.provider;
          return [
            ...(startsGroup ? [<ListSubheader key={`group:${c.key}`}>{pluginHeading(provider)}</ListSubheader>] : []),
            <MenuItem
              key={c.key}
              dense
              role="menuitemcheckbox"
              aria-checked={c.fixed || keys.includes(c.key)}
              disabled={c.fixed}
              onClick={() => toggle(c.key)}
            >
              <ListItemIcon>
                <Checkbox edge="start" size="small" checked={c.fixed || keys.includes(c.key)} tabIndex={-1} disableRipple />
              </ListItemIcon>
              <ListItemText primary={columnLabel(c)} />
            </MenuItem>,
          ];
        })}
        <Divider />
        <MenuItem
          dense
          onClick={() => {
            onReset();
            setAnchor(null);
          }}
        >
          {t("search.columnsMenu.reset")}
        </MenuItem>
      </Menu>
    </>
  );
}
