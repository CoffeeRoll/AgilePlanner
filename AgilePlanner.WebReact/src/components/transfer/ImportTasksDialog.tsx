import { useState } from "react";
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  Dialog,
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
import { apiErrorMessage } from "../../apiError";
import type { ImportDecisionsDto, ImportPreviewDto } from "../../types";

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
        setError("That file is not readable JSON.");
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
        const parts = [
          `Imported ${result.created} task${result.created === 1 ? "" : "s"}` +
            (result.firstRef && result.lastRef && result.created > 0
              ? ` as ${result.firstRef} to ${result.lastRef}`
              : ""),
          result.replaced > 0 ? `${result.replaced} replaced` : null,
          result.joined > 0 ? `${result.joined} epic(s) joined` : null,
          ...result.notices.map((n) => n.message),
        ].filter(Boolean);
        setDone({ text: parts.join(". ") + ".", cardIds: result.cardIds });
        onImported?.(result.cardIds);
      })
      .catch((e) => setError(apiErrorMessage(e)));
  };

  const blocked = (preview?.blockers.length ?? 0) > 0;

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>Import tasks into {projectLabel}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          {error && <Alert severity="error">{error}</Alert>}

          {done ? (
            <Alert severity="success">{done.text}</Alert>
          ) : (
            <>
              <Stack direction="row" spacing={2} sx={{ alignItems: "center" }}>
                <Button variant="outlined" component="label" disabled={busy}>
                  Choose file...
                  <input
                    hidden
                    type="file"
                    accept="application/json,.json"
                    onChange={(e) => choose(e.target.files?.[0])}
                  />
                </Button>
                <Typography variant="body2" sx={{ color: "text.secondary", overflowWrap: "anywhere" }}>
                  {file?.name ?? "No file chosen"}
                </Typography>
              </Stack>

              {preview && (
                <>
                  <Typography variant="body2" sx={{ color: "text.secondary" }}>
                    {preview.exportedFrom
                      ? `Exported from "${preview.exportedFrom.projectName}" (${preview.exportedFrom.projectKey}). `
                      : ""}
                    {preview.itemCount} task{preview.itemCount === 1 ? "" : "s"}, {preview.commentCount}{" "}
                    comment{preview.commentCount === 1 ? "" : "s"}, {preview.linkCount} link
                    {preview.linkCount === 1 ? "" : "s"}.
                  </Typography>

                  {blocked ? (
                    <Alert severity="error">
                      <Stack spacing={0.5}>
                        {preview.blockers.map((b) => (
                          <span key={b}>{b}</span>
                        ))}
                      </Stack>
                    </Alert>
                  ) : (
                    <Stack spacing={2} divider={<Divider flexItem />}>
                      <Typography variant="body2">
                        <b>
                          {preview.createCount} task{preview.createCount === 1 ? "" : "s"} will be created
                        </b>
                        {preview.firstNewRef && preview.lastNewRef
                          ? ` as ${preview.firstNewRef} to ${preview.lastNewRef}`
                          : ""}
                        {preview.replaceCount > 0 ? `, ${preview.replaceCount} replaced` : ""}
                        {preview.joinCount > 0 ? `, ${preview.joinCount} epic(s) joined` : ""}.
                      </Typography>

                      {preview.sprints.length > 0 && (
                        <Section title="Sprints">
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
                                  <Chip size="small" label="join it" />
                                  {/* Stated as arithmetic: 20 points becoming 34 is a different
                                      sprint, and that is a decision, not a note. */}
                                  <Typography variant="caption" sx={{ color: "text.secondary" }}>
                                    +{s.addedPoints} pts ({s.currentPoints ?? 0} -{">"}{" "}
                                    {(s.currentPoints ?? 0) + s.addedPoints})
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
                                      not here - create it (otherwise these {s.itemCount} item(s) import
                                      unassigned)
                                    </Typography>
                                  }
                                />
                              )}
                            </Stack>
                          ))}
                        </Section>
                      )}

                      {preview.sameItems.length > 0 && (
                        <Section title="Already here">
                          <Typography variant="caption" sx={{ color: "text.secondary" }}>
                            This file came from this project, so these refs are identities rather than
                            coincidences. Replace overwrites the fields the file carries and leaves the rest
                            alone.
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
                                  Replace {m.existingRef} with "{m.title}"
                                </Typography>
                              }
                            />
                          ))}
                        </Section>
                      )}

                      {preview.titleMatches.length > 0 && (
                        <Section title="Same title as an existing task">
                          <Typography variant="caption" sx={{ color: "text.secondary" }}>
                            {preview.titleMatches.length} incoming task(s) share a title with something here.
                            They are being created as new items - titles collide honestly, and merging two
                            different tasks cannot be undone by deleting one.
                          </Typography>
                          {preview.titleMatches.map((m) => (
                            <Typography key={m.ref} variant="body2" sx={{ color: "text.secondary" }}>
                              {m.existingRef} | {m.title}
                            </Typography>
                          ))}
                        </Section>
                      )}

                      {preview.plugins.length > 0 && (
                        <Section title="Plugin data">
                          {preview.plugins.map((p) => (
                            <Stack key={p.key} spacing={0.25}>
                              <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                                <Typography variant="body2" sx={{ fontWeight: 500 }}>
                                  {p.name}
                                </Typography>
                                {p.installed ? (
                                  <Chip size="small" color="success" variant="outlined" label="import" />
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
                                    label={<Typography variant="caption">keep for later</Typography>}
                                  />
                                )}
                              </Stack>
                              {!p.installed && (
                                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                                  Not installed here. Install {p.name}
                                  {p.version ? ` ${p.version}` : ""} to use this data, or it is dropped.
                                </Typography>
                              )}
                            </Stack>
                          ))}
                        </Section>
                      )}

                      {preview.attention.length > 0 && (
                        <Section title="Needs attention">
                          {preview.attention.map((n) => (
                            <Stack key={n.kind + n.message} direction="row" spacing={1}>
                              <WarningAmberIcon color="warning" fontSize="small" />
                              <Typography variant="body2">{n.message}</Typography>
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
          {done ? "Close" : "Cancel"}
        </Button>
        {!done && (
          <Button
            variant="contained"
            onClick={confirm}
            disabled={busy || preview == null || blocked || preview.itemCount === 0}
          >
            {importing ? "Importing..." : `Import ${preview?.itemCount ?? 0} tasks`}
          </Button>
        )}
      </DialogActions>
    </Dialog>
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
