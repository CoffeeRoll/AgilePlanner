import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Card,
  CardContent,
  CardHeader,
  IconButton,
  List,
  ListItem,
  ListItemText,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import LockIcon from "@mui/icons-material/Lock";
import { useAddLinkTypeMutation, useDeleteLinkTypeMutation, useGetLinkTypesQuery } from "../store/api";
import { apiErrorMessage } from "../apiError";

/** Application-level card-link relations: undeletable built-ins plus custom types. */
export default function LinkTypesSettings() {
  const { data: linkTypes = [] } = useGetLinkTypesQuery();
  const [addLinkType] = useAddLinkTypeMutation();
  const [deleteLinkType] = useDeleteLinkTypeMutation();
  const { t } = useTranslation();

  const [forward, setForward] = useState("");
  const [reverse, setReverse] = useState("");
  const [error, setError] = useState<string | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(apiErrorMessage(e));
    }
  };

  const add = () =>
    run(async () => {
      if (!forward.trim()) return;
      await addLinkType({ forwardLabel: forward.trim(), reverseLabel: reverse.trim() || forward.trim() }).unwrap();
      setForward("");
      setReverse("");
    });

  return (
    <Card>
      <CardHeader
        title={t("systemSettings.linkTypes.title")}
        subheader={t("systemSettings.linkTypes.subtitle")}
      />
      <CardContent>
        {error && (
          <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
            {error}
          </Alert>
        )}

        <List dense>
          {linkTypes.map((lt) => (
            <ListItem
              key={lt.id}
              disableGutters
              secondaryAction={
                lt.isBuiltIn ? (
                  <LockIcon fontSize="small" color="disabled" titleAccess={t("systemSettings.linkTypes.builtInLocked")} />
                ) : (
                  <IconButton edge="end" onClick={() => run(() => deleteLinkType(lt.id).unwrap())} aria-label={t("systemSettings.linkTypes.delete")}>
                    <DeleteOutlineIcon />
                  </IconButton>
                )
              }
            >
              <ListItemText
                primary={`${lt.forwardLabel}${lt.reverseLabel !== lt.forwardLabel ? ` / ${lt.reverseLabel}` : ""}`}
                secondary={lt.isBuiltIn ? t("systemSettings.linkTypes.builtIn") : t("systemSettings.linkTypes.custom")}
              />
            </ListItem>
          ))}
        </List>

        <Typography variant="subtitle2" sx={{ mt: 1 }}>
          {t("systemSettings.linkTypes.add")}
        </Typography>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{
          mt: 1
        }}>
          <TextField
            size="small"
            label={t("systemSettings.linkTypes.forward")}
            placeholder={t("systemSettings.linkTypes.forwardPlaceholder")}
            value={forward}
            onChange={(e) => setForward(e.target.value)}
            sx={{ flex: 1 }}
          />
          <TextField
            size="small"
            label={t("systemSettings.linkTypes.reverse")}
            placeholder={t("systemSettings.linkTypes.reversePlaceholder")}
            value={reverse}
            onChange={(e) => setReverse(e.target.value)}
            sx={{ flex: 1 }}
          />
          <Button variant="contained" disabled={!forward.trim()} onClick={add}>
            {t("common.add")}
          </Button>
        </Stack>
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            display: "block",
            mt: 1
          }}>
          {t("systemSettings.linkTypes.hint")}
        </Typography>
      </CardContent>
    </Card>
  );
}
