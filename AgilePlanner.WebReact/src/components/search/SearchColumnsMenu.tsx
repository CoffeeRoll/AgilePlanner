import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, Checkbox, Divider, ListItemIcon, ListItemText, Menu, MenuItem } from "@mui/material";
import ViewColumnIcon from "@mui/icons-material/ViewColumn";
import { SEARCH_COLUMNS, type SearchColumn } from "../../searchColumns";

interface Props {
  shown: SearchColumn[];
  onChange: (keys: string[]) => void;
  onReset: () => void;
}

/** Which columns the results show (Specs/AdvancedSearch.md D8). The ref and title always are. */
export default function SearchColumnsMenu({ shown, onChange, onReset }: Props) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const keys = shown.map((c) => c.key);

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
        {SEARCH_COLUMNS.map((c) => (
          <MenuItem
            key={c.key}
            dense
            role="menuitemcheckbox"
            aria-checked={keys.includes(c.key)}
            disabled={c.fixed}
            onClick={() => toggle(c.key)}
          >
            <ListItemIcon>
              <Checkbox edge="start" size="small" checked={keys.includes(c.key)} tabIndex={-1} disableRipple />
            </ListItemIcon>
            <ListItemText primary={t(c.labelKey)} />
          </MenuItem>
        ))}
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
