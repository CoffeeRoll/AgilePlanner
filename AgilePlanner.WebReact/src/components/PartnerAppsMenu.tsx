import { useState } from "react";
import {
  Divider,
  IconButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Tooltip,
  Typography,
} from "@mui/material";
import AppsIcon from "@mui/icons-material/Apps";
import OpenInNewIcon from "@mui/icons-material/OpenInNew";
import { useTranslation } from "react-i18next";import { useGetPartnerAppsQuery } from "../store/api";

/**
 * The waffle beside the product name: the other apps this deployment is wired to (AP-25).
 *
 * The problem it solves is discoverability. Before this, the only route to Gitea or the wiki was
 * knowing they existed or finding a link somebody had pasted into a ticket.
 *
 * RENDERS NOTHING WHEN THE MENU IS EMPTY. A waffle that opens onto a blank list is worse than no
 * waffle: it reads as a broken feature rather than an unconfigured one, and until a system
 * administrator has added something there is genuinely nothing to navigate to.
 */
export default function PartnerAppsMenu() {
  const { data: apps = [] } = useGetPartnerAppsQuery();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { t } = useTranslation();
  if (apps.length === 0) {
    return null;
  }

  return (
    <>
      <Tooltip title={t("shell.partnerApps.title")}>
        <IconButton
          color="inherit"
          aria-label={t("shell.partnerApps.title")}
          aria-haspopup="true"
          onClick={(e) => setAnchor(e.currentTarget)}
          sx={{
            flexShrink: 0,
            // Pulled flush with the toolbar's content edge, the way `edge="start"` does for the
            // navigation button. Only from md up, because below that the navigation button is
            // visible and already owns the edge - applying it there would drag this on top of it.
            ml: { md: -1 },
          }}
        >
          <AppsIcon />
        </IconButton>
      </Tooltip>

      {/* Separates the waffle from the product name, so it reads as its own control rather than
          as decoration attached to the brand. */}
      <Divider orientation="vertical" flexItem sx={{ my: 1.5, borderColor: "currentColor", opacity: 0.3 }} />

      <Menu
        anchorEl={anchor}
        open={Boolean(anchor)}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "left" }}
        transformOrigin={{ vertical: "top", horizontal: "left" }}
        slotProps={{ paper: { sx: { minWidth: 220 } } }}
      >
        <Typography variant="caption" sx={{ px: 2, py: 0.5, display: "block", color: "text.secondary" }}>
          {t("shell.partnerApps.title")}
        </Typography>
        <Divider />
        {apps.map((app, i) => (
          <MenuItem
            // Position is the only handle an entry has: the menu is one ordered list with no ids.
            key={`${app.label}-${i}`}
            component="a"
            href={app.url ?? undefined}
            // A partner app is a different application, so it opens in its own tab rather than
            // replacing work in progress here. `noopener` because without it the opened page gets a
            // handle on this window through window.opener and can navigate it elsewhere - and these
            // addresses are set by an administrator for every user.
            target="_blank"
            rel="noopener noreferrer"
            onClick={() => setAnchor(null)}
          >
            <ListItemText primary={app.label} />
            <ListItemIcon sx={{ minWidth: "auto", ml: 1 }}>
              <OpenInNewIcon fontSize="small" />
            </ListItemIcon>
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
