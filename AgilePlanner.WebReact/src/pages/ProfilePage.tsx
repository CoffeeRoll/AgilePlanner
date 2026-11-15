import { useRef, useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Divider,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import PhotoCameraIcon from "@mui/icons-material/PhotoCamera";
import { useGetMeQuery, useUpdateMeMutation } from "../store/api";
import { useTranslation } from "react-i18next";
import UserAvatar from "../components/UserAvatar";
import LanguageSettings from "../components/LanguageSettings";
import { i18n } from "../i18n";
import { apiErrorMessage } from "../apiError";

// Resize/crop an uploaded image to a small square JPEG data URL so avatars stay tiny.
// Outside React, so it translates through the instance; the message is built when the read
// fails, in whatever locale is active then.
function toResizedDataUrl(file: File, size = 128): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => {
      const img = new Image();
      img.onload = () => {
        const canvas = document.createElement("canvas");
        canvas.width = size;
        canvas.height = size;
        const ctx = canvas.getContext("2d");
        if (!ctx) return reject(new Error(i18n.t("settings.profile.canvasUnsupported")));
        const scale = Math.max(size / img.width, size / img.height);
        const w = img.width * scale;
        const h = img.height * scale;
        ctx.drawImage(img, (size - w) / 2, (size - h) / 2, w, h);
        resolve(canvas.toDataURL("image/jpeg", 0.85));
      };
      img.onerror = () => reject(new Error(i18n.t("settings.profile.imageUnreadable")));
      img.src = reader.result as string;
    };
    reader.onerror = () => reject(new Error(i18n.t("settings.profile.fileUnreadable")));
    reader.readAsDataURL(file);
  });
}

export default function ProfilePage() {
  const { t } = useTranslation();
  const { data: me } = useGetMeQuery();
  const [updateMe, { isLoading: saving }] = useUpdateMeMutation();
  const fileRef = useRef<HTMLInputElement>(null);

  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [image, setImage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useAdjustOnChange([me], () => {
    if (me) {
      setFirstName(me.firstName ?? "");
      setLastName(me.lastName ?? "");
      setImage(me.profileImageUrl ?? null);
    }
  });

  // Save enables only on real changes; it disabling again after a save signals success.
  const dirty =
    me != null &&
    (firstName !== (me.firstName ?? "") || lastName !== (me.lastName ?? "") || image !== (me.profileImageUrl ?? null));

  const pickFile = async (file?: File) => {
    if (!file) return;
    setError(null);
    try {
      setImage(await toResizedDataUrl(file));
    } catch (e) {
      setError(apiErrorMessage(e, t("settings.profile.imageFailed")));
    }
  };

  const save = async () => {
    setError(null);
    setSaved(false);
    try {
      await updateMe({ firstName: firstName || null, lastName: lastName || null, profileImageUrl: image }).unwrap();
      setSaved(true);
    } catch (e) {
      setError(apiErrorMessage(e, t("settings.profile.saveFailed")));
    }
  };

  const displayName = `${firstName} ${lastName}`.trim() || me?.username;

  return (
    <Box sx={{ maxWidth: 560 }}>
      <Typography variant="h4" sx={{
        mb: 2
      }}>
        {t("settings.title")}
      </Typography>

      <Card>
        <CardContent>
          <Typography variant="h6" gutterBottom>
            {t("settings.profile.title")}
          </Typography>
          {error && (
            <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
              {error}
            </Alert>
          )}
          {saved && (
            <Alert severity="success" sx={{ mb: 2 }} onClose={() => setSaved(false)}>
              {t("settings.profile.saved")}
            </Alert>
          )}

          <Stack
            direction="row"
            spacing={3}
            sx={{
              alignItems: "center",
              mb: 3
            }}>
            <UserAvatar name={displayName} imageUrl={image} size={96} tooltip={false} />
            <Box>
              <Button
                variant="outlined"
                startIcon={<PhotoCameraIcon />}
                onClick={() => fileRef.current?.click()}
              >
                {t("settings.profile.uploadPicture")}
              </Button>
              {image && (
                <Button color="inherit" sx={{ ml: 1 }} onClick={() => setImage(null)}>
                  {t("settings.profile.removePicture")}
                </Button>
              )}
              <input
                ref={fileRef}
                type="file"
                accept="image/*"
                hidden
                onChange={(e) => pickFile(e.target.files?.[0])}
              />
              <Typography
                variant="caption"
                sx={{
                  color: "text.secondary",
                  display: "block",
                  mt: 1
                }}>
                {me?.username} - {me?.email}
              </Typography>
            </Box>
          </Stack>

          <Divider sx={{ mb: 3 }} />

          <Stack spacing={2}>
            <TextField label={t("settings.profile.firstName")} value={firstName} onChange={(e) => setFirstName(e.target.value)} />
            <TextField label={t("settings.profile.lastName")} value={lastName} onChange={(e) => setLastName(e.target.value)} />
            <Box>
              <Button variant="contained" onClick={save} disabled={!dirty || saving}>
                {saving ? t("settings.profile.saving") : t("settings.profile.save")}
              </Button>
            </Box>
          </Stack>
        </CardContent>
      </Card>

      <LanguageSettings />
    </Box>
  );
}
