import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router-dom";
import {
  Alert,
  Box,
  Breadcrumbs,
  Button,
  Link,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import { useGetAvailablePluginsQuery, useGetMeQuery } from "../store/api";
import PluginInstallSection from "../components/PluginInstallSection";

/** Which slice of the catalog is on screen. */
type Filter = "all" | "available" | "installed" | "updates";

/**
 * Browsing and installing plugins, on a page of its own.
 *
 * A page rather than a section of System settings -> Plugins: browsing a catalog is a task you
 * arrive at wanting to look around, and does not belong in a tab with the on/off switches and
 * capability approvals for what is already installed. A page also gives searching and filtering
 * somewhere to live without crowding that tab.
 *
 * System administrators only, like everything it calls. The check here is presentation - the
 * endpoints enforce it - but a page that renders empty and unexplained is its own kind of bug.
 */
export default function PluginBrowsePage() {
  const { data: me } = useGetMeQuery();
  const { data } = useGetAvailablePluginsQuery();
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<Filter>("all");
  const { t } = useTranslation();

  const counts = useMemo(() => {
    const plugins = data?.plugins ?? [];
    return {
      all: plugins.length,
      available: plugins.filter((p) => !p.installed).length,
      installed: plugins.filter((p) => p.installed).length,
      updates: plugins.filter((p) => p.updateAvailable).length,
    };
  }, [data]);

  if (me && !me.isSystemAdmin) {
    return (
      <Alert severity="warning">
        {t("plugins.browse.adminOnly")}
      </Alert>
    );
  }

  return (
    <Box sx={{ maxWidth: 900 }}>
      <Breadcrumbs sx={{ mb: 1 }}>
        <Link component={RouterLink} to="/system" underline="hover" color="inherit">
          {t("systemSettings.title")}
        </Link>
        <Typography sx={{
          color: "text.primary"
        }}>{t("plugins.browse.crumb")}</Typography>
      </Breadcrumbs>

      <Typography variant="h4">{t("plugins.browse.title")}</Typography>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("plugins.browse.intro")}
      </Typography>

      <Stack
        direction={{ xs: "column", sm: "row" }}
        spacing={1}
        sx={{
          alignItems: "center",
          mb: 2
        }}>
        <TextField
          size="small"
          fullWidth
          placeholder={t("plugins.browse.search")}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          slotProps={{ input: { startAdornment: <SearchIcon fontSize="small" sx={{ mr: 1, opacity: 0.6 }} /> } }}
        />
        {/* Counts on the buttons, so "nothing here" is distinguishable from "nothing matched" -
            and so an update waiting to be applied is visible without hunting for it. */}
        <ToggleButtonGroup
          size="small"
          exclusive
          value={filter}
          onChange={(_, v: Filter | null) => v && setFilter(v)}
        >
          <ToggleButton value="all">{t("plugins.browse.filters.all", { count: counts.all })}</ToggleButton>
          <ToggleButton value="available">{t("plugins.browse.filters.available", { count: counts.available })}</ToggleButton>
          <ToggleButton value="installed">{t("plugins.browse.filters.installed", { count: counts.installed })}</ToggleButton>
          <ToggleButton value="updates">{t("plugins.browse.filters.updates", { count: counts.updates })}</ToggleButton>
        </ToggleButtonGroup>
      </Stack>

      <PluginInstallSection query={query} filter={filter} />

      <Button component={RouterLink} to="/system" sx={{ mt: 3 }}>
        {t("plugins.browse.back")}
      </Button>
    </Box>
  );
}
