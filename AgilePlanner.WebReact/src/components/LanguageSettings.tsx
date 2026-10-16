import { useState } from "react";
import { Alert, Card, CardContent, MenuItem, TextField, Typography } from "@mui/material";
import { useTranslation } from "react-i18next";
import { useGetMyPreferencesQuery, useUpdateMyPreferencesMutation } from "../store/api";
import { apiErrorMessage } from "../apiError";

/** A select cannot hold null, so "no choice" travels as the empty string. */
const AUTOMATIC = "";

/**
 * Each locale named in its own language ("Deutsch", not "German"), so a reader can find theirs
 * whatever language the page is in. Deliberately not the app's locale.
 */
const ownName = (tag: string) =>
  new Intl.DisplayNames([tag], { type: "language", languageDisplay: "standard" }).of(tag) ?? tag;

/**
 * The user's language (Specs/Internationalization.md 5.1). Saved to their account rather than
 * this browser, so it follows them to other devices.
 *
 * Saves on change, with no button: there is nothing else on the card to save with it.
 */
export default function LanguageSettings() {
  const { t } = useTranslation();
  const { data: prefs, isFetching } = useGetMyPreferencesQuery();
  const [update, { isLoading: saving }] = useUpdateMyPreferencesMutation();
  const [picked, setPicked] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const supported = prefs?.supportedLocales ?? [];
  // A saved locale the deployment has since dropped shows as Automatic, because that is what the
  // app now does with it.
  const saved = prefs?.locale && supported.includes(prefs.locale) ? prefs.locale : AUTOMATIC;
  // The pick shows while it saves and reloads, rather than the select snapping back to the old
  // value for a round trip.
  const shown = picked !== null && (saving || isFetching) ? picked : saved;

  const choose = async (value: string) => {
    setPicked(value);
    setError(null);
    try {
      await update({ locale: value === AUTOMATIC ? null : value }).unwrap();
    } catch (e) {
      setPicked(null);
      setError(apiErrorMessage(e, t("settings.language.saveFailed")));
    }
  };

  return (
    <Card sx={{ mt: 2 }}>
      <CardContent>
        <Typography variant="h6" gutterBottom>
          {t("settings.language.title")}
        </Typography>
        {error && (
          <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
            {error}
          </Alert>
        )}
        <TextField
          select
          fullWidth
          label={t("settings.language.label")}
          value={shown}
          disabled={!prefs || saving}
          onChange={(e) => void choose(e.target.value)}
          // Without these an empty value renders as a blank field, hiding that Automatic is the
          // current choice.
          slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}
        >
          <MenuItem value={AUTOMATIC}>{t("settings.language.automatic")}</MenuItem>
          {supported.map((tag) => (
            <MenuItem key={tag} value={tag} lang={tag}>
              {ownName(tag)}
            </MenuItem>
          ))}
        </TextField>
      </CardContent>
    </Card>
  );
}
