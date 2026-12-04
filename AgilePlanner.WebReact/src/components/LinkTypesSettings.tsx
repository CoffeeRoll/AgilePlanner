import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Card,
  CardContent,
  CardHeader,
  Checkbox,
  FormControlLabel,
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
import { useAddLinkTypeMutation, useDeleteLinkTypeMutation, useGetLinkTypesQuery, useUpdateLinkTypeMutation } from "../store/api";
import { apiErrorMessage } from "../apiError";

/** A type that reads the same both ways ("Relates to") has no direction, so it cannot set an order. */
function isSymmetric(forward: string, reverse: string): boolean {
  return !reverse.trim() || forward.trim() === reverse.trim();
}

/** Application-level card-link relations: undeletable built-ins plus custom types. */
export default function LinkTypesSettings() {
  const { data: linkTypes = [] } = useGetLinkTypesQuery();
  const [addLinkType] = useAddLinkTypeMutation();
  const [deleteLinkType] = useDeleteLinkTypeMutation();
  const [updateLinkType] = useUpdateLinkTypeMutation();
  const { t } = useTranslation();

  const [forward, setForward] = useState("");
  const [reverse, setReverse] = useState("");
  const [setsOrder, setSetsOrder] = useState(false);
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
      const reverseLabel = reverse.trim() || forward.trim();
      await addLinkType({
        forwardLabel: forward.trim(),
        reverseLabel,
        setsOrder: setsOrder && !isSymmetric(forward, reverseLabel),
      }).unwrap();
      setForward("");
      setReverse("");
      setSetsOrder(false);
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
              sx={{ pr: 30 }}
              secondaryAction={
                <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                  {isSymmetric(lt.forwardLabel, lt.reverseLabel) ? (
                    <Typography variant="caption" sx={{ color: "text.secondary", minWidth: 120 }}>
                      {t("systemSettings.linkTypes.noDirection")}
                    </Typography>
                  ) : (
                    <FormControlLabel
                      sx={{ minWidth: 120, mr: 0 }}
                      control={
                        <Checkbox
                          size="small"
                          checked={lt.setsOrder}
                          onChange={(e) => run(() => updateLinkType({ id: lt.id, setsOrder: e.target.checked }).unwrap())}
                          slotProps={{ input: { "aria-label": t("systemSettings.linkTypes.setsOrderNamed", { label: lt.forwardLabel }) } }}
                        />
                      }
                      label={<Typography variant="caption">{t("systemSettings.linkTypes.setsOrder")}</Typography>}
                    />
                  )}
                  {lt.isBuiltIn ? (
                    <LockIcon fontSize="small" color="disabled" titleAccess={t("systemSettings.linkTypes.builtInLocked")} />
                  ) : (
                    <IconButton edge="end" onClick={() => run(() => deleteLinkType(lt.id).unwrap())} aria-label={t("systemSettings.linkTypes.delete")}>
                      <DeleteOutlineIcon />
                    </IconButton>
                  )}
                </Stack>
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
          <FormControlLabel
            control={
              <Checkbox
                size="small"
                checked={setsOrder}
                disabled={isSymmetric(forward, reverse.trim() || forward)}
                onChange={(e) => setSetsOrder(e.target.checked)}
              />
            }
            label={t("systemSettings.linkTypes.setsOrder")}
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
          {t("systemSettings.linkTypes.hint")} {t("systemSettings.linkTypes.setsOrderHint")}
        </Typography>
      </CardContent>
    </Card>
  );
}
