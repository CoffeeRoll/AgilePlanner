import { useState } from "react";
import { Trans, useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  Stack,
  Typography,
} from "@mui/material";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import { useImportTasksMutation, usePreviewTaskImportMutation } from "../../store/api";
import { apiErrorMessage, apiMessageText } from "../../apiError";
import { formatList } from "../../format";
import { importResultText } from "../../taskTransfer";
import type { ImportDecisionsDto, ImportPreviewDto } from "../../types";
import ResponsiveDialog from "../ResponsiveDialog";

interface Props {
  projectId: number;
  /** The project being imported INTO, for the title - an import is always into somewhere. */
  projectLabel: string;
  onClose: () => void;
  /** Called once something has actually been written, so the page can offer to show it. */
  onImported?: (cardIds: number[]) => void;
}

const noDecisions: ImportDecisionsDto = { keepPluginData: [], createSprints: [], replace: {} };

/**
 * Import: choose a file, see what it would do, then confirm (Specs/ImportExport.md).
 *
 * The preview is the whole point. An import is a bulk write, and the only defence against a file
 * that resolves badly is seeing what it resolves to first - which sprints it joins and by how many
 * points, which titles collide, whose plugin data has nowhere to go. Nothing is written until
 * somebody has read that and pressed Import, exactly as a plugin install works here.
 */
export default function ImportTasksDialog({ projectId, projectLabel, onClose, onImported }: Props) {
  const [file, setFile] = useState<{ name: string; document: unknown } | null>(null);
  const [preview, setPreview] = useState<ImportPreviewDto | null>(null);
  const [decisions, setDecisions] = useState<ImportDecisionsDto>(noDecisions);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<{ text: string; cardIds: number[] } | null>(null);
  const [runPreview, { isLoading: previewing }] = usePreviewTaskImportMutation();
  const [runImport, { isLoading: importing }] = useImportTasksMutation();
  const { t } = useTranslation();

  const busy = previewing || importing;

  /** Re-previews with the decisions as they stand, so changing one shows its consequence rather
   * than requiring a leap of faith. */
  const refresh = (document: unknown, next: ImportDecisionsDto) => {
    setError(null);
    runPreview({ projectId, document, decisions: next })
      .unwrap()
      .then(setPreview)
      .catch((e) => setError(apiErrorMessage(e)));
  };

  const choose = (chosen: File | undefined) => {
    if (!chosen) return;
    setPreview(null);
    setDone(null);
    setDecisions(noDecisions);
    chosen
      .text()
      .then((text) => {
        const document = JSON.parse(text) as unknown;
        setFile({ name: chosen.name, document });
        refresh(document, noDecisions);
      })
      .catch(() => {
        setFile(null);
        setError(t("transfer.import.notJson"));
      });
  };

  const decide = (next: ImportDecisionsDto) => {
    setDecisions(next);
    if (file) refresh(file.document, next);
  };

  const toggle = (list: string[], value: string): string[] =>
    list.includes(value) ? list.filter((v) => v !== value) : [...list, value];

  const confirm = () => {
    if (!file) return;
    setError(null);
    runImport({ projectId, document: file.document, decisions })
      .unwrap()
      .then((result) => {
        setDone({ text: importResultText(result), cardIds: result.cardIds });
        onImported?.(result.cardIds);
      })
      .catch((e) => setError(apiErrorMessage(e)));
  };

  const blocked = (preview?.blockers.length ?? 0) > 0;

  return (
    <ResponsiveDialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("transfer.import.title", { project: projectLabel })}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}

          {done ? (
            <Alert severity="success">{done.text}</Alert>
          ) : (
            <>
              <Stack direction="row" spacing={2} sx={{ alignItems: "center" }}>
                <Button variant="outlined" component="label" disabled={busy}>
                  {t("transfer.import.chooseFile")}
                  <input
                    hidden
                    type="file"
                    accept="application/json,.json"
                    onChange={(e) => choose(e.target.files?.[0])}
                  />
                </Button>
                <Typography variant="body2" sx={{ color: "text.secondary", overflowWrap: "anywhere" }}>
                  {file?.name ?? t("transfer.import.noFile")}
                </Typography>
              </Stack>

              {preview && (
                <>
                  <Typography variant="body2" sx={{ color: "text.secondary" }}>
                    {preview.exportedFrom
                      ? `${t("transfer.import.exportedFrom", {
                          name: preview.exportedFrom.projectName,
                          key: preview.exportedFrom.projectKey,
                        })} `
                      : ""}
                    {t("transfer.import.contents", {
                      list: formatList([
                        t("transfer.import.tasks", { count: preview.itemCount }),
                        t("transfer.import.comments", { count: preview.commentCount }),
                        t("transfer.import.links", { count: preview.linkCount }),
                      ]),
                    })}
                  </Typography>

                  {blocked ? (
                    <Alert severity="error">
                      <Stack spacing={0.5}>
                        {preview.blockersCoded.map((b) => (
                          <span key={b.detail}>{apiMessageText(b)}</span>
                        ))}
                      </Stack>
                    </Alert>
                  ) : (
                    <Stack spacing={2} divider={<Divider flexItem />}>
                      <Typography variant="body2">
                        {preview.firstNewRef && preview.lastNewRef ? (
                          <Trans
                            i18nKey="transfer.import.willCreateRange"
                            count={preview.createCount}
                            components={{
                              b: <b />,
                              // The refs go in as the tags' children, which React renders as
                              // text: only numbers are interpolated into a <Trans> string.
                              first: <span>{preview.firstNewRef}</span>,
                              last: <span>{preview.lastNewRef}</span>,
                            }}
                          />
                        ) : (
                          <Trans i18nKey="transfer.import.willCreate" count={preview.createCount} components={{ b: <b /> }} />
                        )}
                        {preview.replaceCount > 0 && ` ${t("transfer.import.willReplace", { count: preview.replaceCount })}`}
                        {preview.joinCount > 0 && ` ${t("transfer.import.willJoin", { count: preview.joinCount })}`}
                      </Typography>

                      {preview.sprints.length > 0 && (
                        <Section title={t("transfer.import.sections.sprints")}>
                          {preview.sprints.map((s) => (
                            <Stack
                              key={s.name}
                              direction="row"
                              spacing={1}
                              sx={{ alignItems: "center", flexWrap: "wrap" }}
                            >
                              <Typography variant="body2" sx={{ fontWeight: 500 }}>
                                {s.name}
                              </Typography>
                              {s.existsHere ? (
                                <>
                                  <Chip size="small" label={t("transfer.import.joinSprint")} />
                                  {/* Stated as arithmetic: 20 points becoming 34 is a different
                                      sprint, and that is a decision, not a note. */}
                                  <Typography variant="caption" sx={{ color: "text.secondary" }}>
                                    {t("transfer.import.sprintPoints", {
                                      added: s.addedPoints,
                                      from: s.currentPoints ?? 0,
                                      to: (s.currentPoints ?? 0) + s.addedPoints,
                                    })}
                                  </Typography>
                                </>
                              ) : (
                                <FormControlLabel
                                  control={
                                    <Checkbox
                                      size="small"
                                      checked={s.action === "create"}
                                      disabled={busy}
                                      onChange={() =>
                                        decide({
                                          ...decisions,
                                          createSprints: toggle(decisions.createSprints, s.name),
                                        })
                                      }
                                    />
                                  }
                                  label={
                                    <Typography variant="caption">
                                      {t("transfer.import.createSprint", { count: s.itemCount })}
                                    </Typography>
                                  }
                                />
                              )}
                            </Stack>
                          ))}
                        </Section>
                      )}

                      {preview.sameItems.length > 0 && (
                        <Section title={t("transfer.import.sections.same")}>
                          <Typography variant="caption" sx={{ color: "text.secondary" }}>
                            {t("transfer.import.sameExplain")}
                          </Typography>
                          {preview.sameItems.map((m) => (
                            <FormControlLabel
                              key={m.ref}
                              control={
                                <Checkbox
                                  size="small"
                                  checked={decisions.replace[m.ref] != null}
                                  disabled={busy}
                                  onChange={(e) => {
                                    const replace = { ...decisions.replace };
                                    if (e.target.checked) replace[m.ref] = m.existingCardId;
                                    else delete replace[m.ref];
                                    decide({ ...decisions, replace });
                                  }}
                                />
                              }
                              label={
                                <Typography variant="body2">
                                  {t("transfer.import.replaceItem", { ref: m.existingRef, title: m.title })}
                                </Typography>
                              }
                            />
                          ))}
                        </Section>
                      )}

                      {preview.titleMatches.length > 0 && (
                        <Section title={t("transfer.import.sections.titles")}>
                          <Typography variant="caption" sx={{ color: "text.secondary" }}>
                            {t("transfer.import.titleMatches", { count: preview.titleMatches.length })}
                          </Typography>
                          {preview.titleMatches.map((m) => (
                            <Typography key={m.ref} variant="body2" sx={{ color: "text.secondary" }}>
                              {m.existingRef} · {m.title}
                            </Typography>
                          ))}
                        </Section>
                      )}

                      {preview.plugins.length > 0 && (
                        <Section title={t("transfer.import.sections.plugins")}>
                          {preview.plugins.map((p) => (
                            <Stack key={p.key} spacing={0.25}>
                              <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                                <Typography variant="body2" sx={{ fontWeight: 500 }}>
                                  {p.name}
                                </Typography>
                                {p.installed ? (
                                  <Chip size="small" color="success" variant="outlined" label={t("transfer.import.pluginImport")} />
                                ) : (
                                  <FormControlLabel
                                    control={
                                      <Checkbox
                                        size="small"
                                        checked={decisions.keepPluginData.includes(p.key)}
                                        disabled={busy}
                                        onChange={() =>
                                          decide({
                                            ...decisions,
                                            keepPluginData: toggle(decisions.keepPluginData, p.key),
                                          })
                                        }
                                      />
                                    }
                                    label={<Typography variant="caption">{t("transfer.import.keepForLater")}</Typography>}
                                  />
                                )}
                              </Stack>
                              {!p.installed && (
                                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                                  {t("transfer.import.pluginMissing", { plugin: p.version ? `${p.name} ${p.version}` : p.name })}
                                </Typography>
                              )}
                            </Stack>
                          ))}
                        </Section>
                      )}

                      {preview.attention.length > 0 && (
                        <Section title={t("transfer.import.sections.attention")}>
                          {preview.attention.map((n) => (
                            <Stack key={n.kind + n.message} direction="row" spacing={1}>
                              <WarningAmberIcon color="warning" fontSize="small" />
                              <Typography variant="body2">{apiMessageText(n.messageCoded)}</Typography>
                            </Stack>
                          ))}
                        </Section>
                      )}
                    </Stack>
                  )}
                </>
              )}
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {done ? t("transfer.import.close") : t("common.cancel")}
        </Button>
        {!done && (
          <Button
            variant="contained"
            onClick={confirm}
            disabled={busy || preview == null || blocked || preview.itemCount === 0}
          >
            {importing ? t("transfer.import.importing") : t("transfer.import.submit", { count: preview?.itemCount ?? 0 })}
          </Button>
        )}
      </DialogActions>
    </ResponsiveDialog>
  );
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <Stack spacing={0.5}>
      <Typography variant="subtitle2">{title}</Typography>
      {children}
    </Stack>
  );
}
