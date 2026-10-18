import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Button,
  Chip,
  Divider,
  MenuItem,
  Paper,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import type { RequirementDto } from "../types";
import { REQUIREMENT_STATUSES } from "../requirementStatus";
import MarkdownView from "./MarkdownView";
import ReferencesPanel from "./ReferencesPanel";
import { labelOf, requirementActions, requirementTabs } from "../plugin-registry";
import { formatDate } from "../format";

/**
 * One requirement document: title, status, markdown body (Write / Preview / plugin views), and the
 * references that connect it to the docs elaborating it and the work implementing it.
 *
 * Extracted from the old single-page master-detail editor so it can live on its own route
 * (Specs/Requirements.md). `onDirtyChange` lets the hosting page warn before navigating away with
 * unsaved edits - the hazard that silently discarded work when the old page switched selection.
 */
export default function RequirementEditor({
  requirement,
  canEdit,
  saving,
  onSave,
  onDelete,
  onDirtyChange,
}: {
  requirement: RequirementDto;
  canEdit: boolean;
  saving: boolean;
  onSave: (title: string, body: string, status: string) => void;
  onDelete: () => void;
  onDirtyChange?: (dirty: boolean) => void;
}) {
  const [title, setTitle] = useState(requirement.title);
  const [body, setBody] = useState(requirement.body);
  const [status, setStatus] = useState(requirement.status);
  const { t } = useTranslation();

  // Write/Preview like a GitHub comment box, plus any body views contributed by frontend
  // plugins (e.g. the wikijs plugin's live "Wiki page" tab). Documents with content open
  // rendered; saving flips back to the rendered view.
  const [mode, setMode] = useState<string>(requirement.body.trim() || !canEdit ? "preview" : "write");

  // Server-confirmed updates (e.g. after save) re-sync the form.
  useEffect(() => {
    setTitle(requirement.title);
    setBody(requirement.body);
    setStatus(requirement.status);
  }, [requirement.title, requirement.body, requirement.status]);

  const dirty = title !== requirement.title || body !== requirement.body || status !== requirement.status;

  // Report unsaved state upward so the route can guard navigation.
  useEffect(() => {
    onDirtyChange?.(dirty);
  }, [dirty, onDirtyChange]);

  // Plugin slots. requirementTabs is a static module-level list, so calling each tab's
  // presence hook in order keeps React's hook order stable across renders.
  const slotCtx = { requirement, canEdit };
  const tabPresence = requirementTabs.map((tab) => tab.usePresence(slotCtx));
  const visibleTabs = requirementTabs.filter((_, i) => tabPresence[i].show);
  const preferredTabId = requirementTabs.find((_, i) => tabPresence[i].show && tabPresence[i].preferred)?.id ?? null;

  // A newly available preferred view (e.g. the wiki page once linked) becomes the default,
  // unless the user is actively writing.
  useEffect(() => {
    if (preferredTabId) setMode((m) => (m === "write" ? m : preferredTabId));
  }, [preferredTabId]);

  const activeTab = mode !== "write" && mode !== "preview" ? visibleTabs.find((tab) => tab.id === mode) : undefined;

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack spacing={2}>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <Chip variant="outlined" label={requirement.refCode} />
          <TextField
            fullWidth
            size="small"
            label={t("requirements.fields.title")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            disabled={!canEdit}
            sx={{ flex: 1, minWidth: 240 }}
          />
          <TextField
            select
            size="small"
            label={t("requirements.fields.status")}
            value={status}
            onChange={(e) => setStatus(e.target.value)}
            disabled={!canEdit}
            sx={{ minWidth: 160 }}
          >
            {REQUIREMENT_STATUSES.map((s) => (
              <MenuItem key={s.value} value={s.value}>
                {t(s.labelKey)}
              </MenuItem>
            ))}
          </TextField>
        </Stack>

        <Stack
          direction="row"
          sx={{
            justifyContent: "space-between",
            alignItems: "center",
            flexWrap: "wrap",
            gap: 1
          }}>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={mode}
            onChange={(_, v: string | null) => {
              if (v) setMode(v);
            }}
            aria-label={t("requirements.editor.viewMode")}
          >
            <ToggleButton value="write" disabled={!canEdit} sx={{ px: 1.5, textTransform: "none" }}>
              {t("requirements.editor.write")}
            </ToggleButton>
            <ToggleButton value="preview" sx={{ px: 1.5, textTransform: "none" }}>
              {t("requirements.editor.preview")}
            </ToggleButton>
            {visibleTabs.map((tab) => (
              <ToggleButton key={tab.id} value={tab.id} sx={{ px: 1.5, textTransform: "none" }}>
                {labelOf(tab.label)}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
          <Stack direction="row" spacing={1} sx={{
            alignItems: "center"
          }}>
            {requirementActions.map(({ key, Action }) => (
              <Action key={key} requirement={requirement} canEdit={canEdit} />
            ))}
          </Stack>
        </Stack>

        {canEdit && mode === "write" ? (
          <TextField
            fullWidth
            multiline
            minRows={14}
            label={t("requirements.editor.body")}
            value={body}
            onChange={(e) => setBody(e.target.value)}
            placeholder={t("requirements.editor.bodyPlaceholder")}
          />
        ) : activeTab ? (
          <activeTab.View requirement={requirement} canEdit={canEdit} />
        ) : (
          <Paper variant="outlined" sx={{ p: 2, minHeight: 200, bgcolor: "board.bucket" }}>
            {body.trim() ? (
              <MarkdownView>{body}</MarkdownView>
            ) : (
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {t("requirements.editor.empty")}
              </Typography>
            )}
          </Paper>
        )}

        {canEdit && (
          <Stack
            direction="row"
            spacing={1}
            sx={{
              justifyContent: "space-between",
              alignItems: "center"
            }}>
            <Button color="error" size="small" startIcon={<DeleteOutlineIcon />} onClick={onDelete}>
              {t("common.delete")}
            </Button>
            <Stack direction="row" spacing={1.5} sx={{
              alignItems: "center"
            }}>
              {dirty && (
                <Typography variant="caption" sx={{
                  color: "text.secondary"
                }}>
                  {t("requirements.editor.unsaved")}
                </Typography>
              )}
              <Button
                variant="contained"
                disabled={saving || !dirty || !title.trim()}
                onClick={() => {
                  onSave(title.trim(), body, status);
                  setMode("preview"); // render the markdown once saved
                }}
              >
                {saving ? t("requirements.editor.saving") : t("common.save")}
              </Button>
            </Stack>
          </Stack>
        )}

        <Divider />
        <Typography variant="subtitle1">{t("requirements.editor.references")}</Typography>
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            mt: -1.5
          }}>
          {t("requirements.editor.referencesHint")}
        </Typography>
        <ReferencesPanel
          subject="requirements"
          subjectId={requirement.id}
          projectId={requirement.projectId}
          readOnly={!canEdit}
        />

        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {t("requirements.editor.created", {
            date: formatDate(requirement.createdAt),
            name: requirement.createdByName,
            ref: requirement.refCode,
          })}
        </Typography>
      </Stack>
    </Paper>
  );
}
