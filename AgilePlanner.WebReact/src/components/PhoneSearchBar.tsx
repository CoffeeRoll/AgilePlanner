import { Box, IconButton } from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import ManageSearchIcon from "@mui/icons-material/ManageSearch";
import { Link as RouterLink } from "react-router-dom";
import { useTranslation } from "react-i18next";
import QuickSearch from "./QuickSearch";

/**
 * The top bar on a phone while search is open (Specs/MobileLayout.md D5): back, the quick search
 * across the whole bar, and the advanced search beside it.
 *
 * A phone has no room for a search field beside the bar's other buttons, so search is an icon
 * until it is tapped, and then it takes the whole bar. The advanced search moves in here rather
 * than taking a place of its own while search is closed.
 */
export default function PhoneSearchBar({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  return (
    <>
      <IconButton color="inherit" edge="start" aria-label={t("shell.search.close")} onClick={onClose}>
        <ArrowBackIcon />
      </IconButton>
      <Box sx={{ flexGrow: 1, minWidth: 0 }}>
        <QuickSearch fullWidth autoFocus onDone={onClose} />
      </Box>
      <IconButton color="inherit" component={RouterLink} to="/search" aria-label={t("shell.advancedSearch")} onClick={onClose}>
        <ManageSearchIcon />
      </IconButton>
    </>
  );
}
