import {
  Alert,
  Button,
  Dialog,
  DialogContent,
  DialogTitle,
  Typography,
} from "@mui/material";
import { useTranslation } from "react-i18next";
import {
  useGetSystemPluginSettingValuesQuery,
  useResetSystemPluginSettingValueMutation,
  useSetSystemPluginSettingValuesMutation,
} from "../store/api";
import PluginSettingsForm from "./PluginSettingsForm";

/**
 * One plugin's settings, opened from the gear on its row in the plugin list.
 *
 * This replaced a top-level "Plugin settings" tab, which existed because the forms had previously
 * been rendered inline in every row and made the list unreadable. A dialog keeps that fix while
 * putting the settings back where the plugin is: the row stays one line, and configuring a plugin
 * no longer means finding it a second time in a different list.
 *
 * The query is keyed by plugin name and only runs while the dialog is open, so the list still costs
 * one request rather than one per plugin.
 */
export default function PluginSettingsDialog({
  name,
  enabled,
  open,
  onClose,
}: {
  name: string | null;
  enabled: boolean;
  open: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle sx={{ pb: 0.5 }}>
        {t("plugins.settings.title", { name })}
        <Typography variant="caption" sx={{ color: "text.secondary", display: "block" }}>
          {t("plugins.settings.intro")}
        </Typography>
      </DialogTitle>
      <DialogContent>
        {name && <Settings name={name} enabled={enabled} onClose={onClose} />}
      </DialogContent>
    </Dialog>
  );
}

function Settings({
  name,
  enabled,
  onClose,
}: {
  name: string;
  enabled: boolean;
  onClose: () => void;
}) {
  const { data, isLoading } = useGetSystemPluginSettingValuesQuery(name);
  const [save, { isLoading: saving, error: saveError }] = useSetSystemPluginSettingValuesMutation();
  const [reset] = useResetSystemPluginSettingValueMutation();
  const { t } = useTranslation();

  if (isLoading) {
    return null;
  }

  if (data && data.fields.length === 0) {
    return (
      <>
        <Alert severity="info" variant="outlined" sx={{ mb: 2 }}>
          {t("plugins.settings.nothing", { name })}
        </Alert>
        <Button size="small" onClick={onClose}>
          {t("plugins.settings.close")}
        </Button>
      </>
    );
  }

  return (
    <PluginSettingsForm
      namespace={data?.package}
      fields={data?.fields ?? []}
      disabled={!enabled}
      saving={saving}
      error={saveError ? t("plugins.form.saveFailed") : undefined}
      onSave={(values) => void save({ name, values })}
      onReset={(key) => void reset({ name, key })}
    />
  );
}
