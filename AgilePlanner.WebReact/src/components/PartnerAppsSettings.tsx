import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CardHeader,
  IconButton,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import { apiErrorMessage, apiMessageText } from "../apiError";
import { hasUnsavedChanges, toDraft } from "../partnerApps";
import { moveByIndex } from "../reorder";
import { useGetPartnerAppsAdminQuery, useSavePartnerAppsMutation } from "../store/api";
import type { SavePartnerAppDto } from "../types";

/** An entry whose address comes from the deployment rather than being typed. */
const FROM_DEPLOYMENT = "__deployment__";

/**
 * The partner-apps menu, as system administrators configure it (AP-25).
 *
 * EDITED AS A DRAFT AND SAVED AS A WHOLE, which is unlike the banners page next door. That is not
 * inconsistency for its own sake: the menu is stored as one settings value whose order IS the order
 * of its array, so there is nothing to address a single entry by and no per-entry route to call.
 * Saving row by row would mean inventing ids purely to support it.
 *
 * The cost is that leaving with unsaved changes loses them, so the save button says when there are
 * any.
 */
export default function PartnerAppsSettings() {
  const { data, isLoading } = useGetPartnerAppsAdminQuery();
  const [savePartnerApps, { isLoading: saving }] = useSavePartnerAppsMutation();

  // NULL means "no local edits", and the draft is DERIVED from the server's copy until there are
  // some. Deriving rather than seeding in an effect avoids writing state during an effect, which
  // cascades a render and which the lint rule is right to object to; it also means a refetch is
  // picked up for free while anybody who has started editing keeps their work.
  const [draft, setDraft] = useState<SavePartnerAppDto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [dragged, setDragged] = useState<number | null>(null);
  const { t } = useTranslation();

  const apps = draft ?? (data ? toDraft(data.apps) : []);
  const providers = data?.availableProviders ?? [];
  const dirty = draft !== null && data !== undefined && hasUnsavedChanges(draft, data.apps);

  const update = (i: number, patch: Partial<SavePartnerAppDto>) =>
    setDraft(apps.map((a, j) => (j === i ? { ...a, ...patch } : a)));

  const save = async () => {
    setError(null);
    try {
      await savePartnerApps(apps).unwrap();
      // Back to deriving, so the saved result - including anything the server normalised away -
      // is what is shown rather than the draft that produced it.
      setDraft(null);
    } catch (e) {
      // The server's message names the offending address or provider, which is the useful one.
      setError(apiErrorMessage(e));
    }
  };

  return (
    <Card>
      <CardHeader
        title={t("systemSettings.partnerApps.title")}
        subheader={t("systemSettings.partnerApps.subtitle")}
        action={
          <Stack direction="row" spacing={1}>
            <Button
              startIcon={<AddIcon />}
              onClick={() => setDraft([...apps, { label: "", url: "", provider: null, enabled: true }])}
            >
              {t("systemSettings.partnerApps.add")}
            </Button>
            <Button variant="contained" disabled={!dirty || saving} onClick={() => void save()}>
              {dirty ? t("systemSettings.partnerApps.saveChanges") : t("systemSettings.partnerApps.saved")}
            </Button>
          </Stack>
        }
      />
      <CardContent>
        {error && (
          <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
            {error}
          </Alert>
        )}

        <Typography variant="caption" sx={{ color: "text.secondary", display: "block", mb: 2 }}>
          {t("systemSettings.partnerApps.intro")}
        </Typography>

        {!isLoading && apps.length === 0 && (
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            {t("systemSettings.partnerApps.none")}
          </Typography>
        )}

        <Stack spacing={1}>
          {apps.map((app, i) => {
            // The server explains an entry it cannot resolve; match it up by position, since that
            // is the only handle these have.
            const stored = data?.apps[i];
            const unresolved = stored && !stored.resolved && stored.label === app.label;
            return (
              <Box
                key={i}
                onDragOver={(e) => e.preventDefault()}
                onDrop={(e) => {
                  e.preventDefault();
                  if (dragged !== null) {
                    setDraft(moveByIndex(apps, dragged, i));
                  }
                  setDragged(null);
                }}
                sx={{
                  border: 1,
                  borderColor: unresolved ? "warning.main" : "divider",
                  borderRadius: 1,
                  p: 1,
                  opacity: dragged === i ? 0.4 : 1,
                }}
              >
                <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap" }} useFlexGap>
                  <Tooltip title={t("systemSettings.partnerApps.drag")}>
                    {/* The span carries the drag: MUI's SvgIcon does not take `draggable`. Only the
                        handle starts one, so a click that drifts inside a text field does not. */}
                    <Box
                      component="span"
                      draggable
                      onDragStart={() => setDragged(i)}
                      onDragEnd={() => setDragged(null)}
                      aria-label={t("systemSettings.partnerApps.drag")}
                      sx={{ display: "flex", cursor: "grab", color: "text.secondary" }}
                    >
                      <DragIndicatorIcon fontSize="small" />
                    </Box>
                  </Tooltip>

                  <TextField
                    label={t("systemSettings.partnerApps.name")}
                    value={app.label}
                    onChange={(e) => update(i, { label: e.target.value })}
                    size="small"
                    sx={{ width: 180 }}
                  />

                  <TextField
                    select
                    label={t("systemSettings.partnerApps.source")}
                    value={app.provider ? FROM_DEPLOYMENT : "typed"}
                    onChange={(e) =>
                      // Switching source clears the other one, so an entry can never carry both -
                      // which the server refuses outright.
                      update(i, e.target.value === FROM_DEPLOYMENT
                        ? { provider: providers[0] ?? null, url: null }
                        : { provider: null, url: "" })
                    }
                    size="small"
                    sx={{ width: 160 }}
                    disabled={providers.length === 0}
                    helperText={providers.length === 0 ? t("systemSettings.partnerApps.noProviders") : undefined}
                  >
                    <MenuItem value="typed">{t("systemSettings.partnerApps.typed")}</MenuItem>
                    <MenuItem value={FROM_DEPLOYMENT}>{t("systemSettings.partnerApps.deployment")}</MenuItem>
                  </TextField>

                  {app.provider ? (
                    <TextField
                      select
                      label={t("systemSettings.partnerApps.app")}
                      value={app.provider}
                      onChange={(e) => update(i, { provider: e.target.value })}
                      size="small"
                      sx={{ width: 160 }}
                    >
                      {providers.map((p) => (
                        <MenuItem key={p} value={p}>
                          {p}
                        </MenuItem>
                      ))}
                    </TextField>
                  ) : (
                    <TextField
                      label={t("systemSettings.partnerApps.address")}
                      placeholder="https://example.com" // i18n-exempt: an example address, the same in every language
                      value={app.url ?? ""}
                      onChange={(e) => update(i, { url: e.target.value })}
                      size="small"
                      sx={{ flexGrow: 1, minWidth: 220 }}
                    />
                  )}

                  <Tooltip title={app.enabled ? t("systemSettings.partnerApps.shown") : t("systemSettings.partnerApps.hidden")}>
                    <Switch
                      size="small"
                      checked={app.enabled}
                      onChange={(e) => update(i, { enabled: e.target.checked })}
                    />
                  </Tooltip>

                  <IconButton
                    size="small"
                    aria-label={app.label ? t("systemSettings.partnerApps.remove", { name: app.label }) : t("systemSettings.partnerApps.removeUnnamed")}
                    onClick={() => setDraft(apps.filter((_, j) => j !== i))}
                  >
                    <DeleteOutlineIcon fontSize="small" />
                  </IconButton>
                </Stack>

                {unresolved && (
                  <Alert severity="warning" sx={{ mt: 1 }}>
                    {stored!.detailCoded && apiMessageText(stored!.detailCoded)}
                  </Alert>
                )}
              </Box>
            );
          })}
        </Stack>
      </CardContent>
    </Card>
  );
}
