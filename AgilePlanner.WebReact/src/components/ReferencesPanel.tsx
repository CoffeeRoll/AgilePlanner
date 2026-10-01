import { useState } from "react";
import {
  Autocomplete,
  Button,
  Chip,
  IconButton,
  Link as MuiLink,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import LinkOffIcon from "@mui/icons-material/LinkOff";
import SyncIcon from "@mui/icons-material/Sync";
import {
  useAttachEntityResourceMutation,
  useDetachResourceMutation,
  useGetEntityResourcesQuery,
  useGetResourceProvidersQuery,
  useRefreshResourceMutation,
  useSearchResourcesQuery,
} from "../store/api";
import type { ResourceLinkDto, ResourceRefDto, ResourceSearchResultDto, ResourceSubjectType } from "../types";
import { pluginChipColors } from "../plugin-registry";
import type { ProviderChipColor } from "@agileplanner/plugin-sdk";

/** Chip colors for the CORE providers; external providers contribute theirs via the frontend
 * plugin registry, and unknown providers fall back to default. */
const CORE_PROVIDER_COLORS: Record<string, ProviderChipColor> = {
  card: "primary",
  requirement: "secondary",
  testplan: "info",
  testrun: "success",
  pipeline: "warning",
  link: "default",
};

const providerChipColor = (key: string): ProviderChipColor =>
  CORE_PROVIDER_COLORS[key] ?? pluginChipColors[key] ?? "default";

/** Status chip color, covering the built-in providers' vocabularies. */
function statusColor(status: string): "success" | "secondary" | "error" | "default" {
  switch (status) {
    case "open":
      return "success";
    case "merged":
      return "secondary";
    case "closed":
    case "missing":
      return "error";
    default:
      return "default";
  }
}

/**
 * An entity's slice of the reference graph: anything a provider plugin can resolve - Gitea
 * PRs/issues/commits, Wiki.js pages, work items ("AGP-42"), requirements ("REQ-7"), plain
 * URLs - attached by pasting it. Works for any subject entity (cards, requirements, future
 * types) and renders provider-agnostically, so new backend plugins show up without changes.
 */
export default function ReferencesPanel({
  subject,
  subjectId,
  projectId,
  readOnly,
}: {
  subject: ResourceSubjectType;
  subjectId: number;
  projectId: number;
  readOnly: boolean;
}) {
  const { data: references = [] } = useGetEntityResourcesQuery({ subject, id: subjectId });
  const { data: providers = [] } = useGetResourceProvidersQuery(projectId);
  const [attach, { isLoading: attaching }] = useAttachEntityResourceMutation();
  const [detach] = useDetachResourceMutation();
  const [refresh] = useRefreshResourceMutation();

  const [input, setInput] = useState("");
  const [error, setError] = useState<string | null>(null);

  // Typeahead over every provider (work items, requirements, Gitea, wiki pages) so a
  // reference can be confirmed real - with live title/status - before attaching. Pasting a
  // URL still works: the field is free-form and Add sends whatever it holds.
  const { data: hits = [], isFetching: searching } = useSearchResourcesQuery(
    { projectId, q: input.trim() },
    { skip: !projectId || input.trim().length < 2 || input.includes("://") },
  );

  const providerName = (key: string) => providers.find((p) => p.key === key)?.displayName ?? key;

  const add = (value?: string) => {
    const attachInput = (value ?? input).trim();
    if (!attachInput) return;
    setError(null);
    attach({ subject, id: subjectId, body: { input: attachInput } })
      .unwrap()
      .then(() => setInput(""))
      .catch((e: unknown) => {
        const data = (e as { data?: unknown })?.data;
        setError(typeof data === "string" ? data : "That couldn't be resolved into a reference.");
      });
  };

  // Plain links have nothing to re-fetch; everything else caches title/status worth syncing.
  const refreshable = (r: ResourceRefDto) => r.provider !== "link";

  return (
    <>
      {references.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          No references. Paste a Gitea PR/issue, a wiki page, any URL, or a ref like AGP-42 / REQ-7.
        </Typography>
      ) : (
        <Stack spacing={0.75}>
          {references.map((l: ResourceLinkDto) => (
            <Stack key={l.id} direction="row" spacing={1} sx={{
              alignItems: "center"
            }}>
              <Typography
                variant="body2"
                sx={{
                  color: "text.secondary",
                  minWidth: 140,
                  flexShrink: 0
                }}>
                {l.direction === "outgoing" ? l.relation : `referenced by`}
              </Typography>
              <Chip
                size="small"
                variant="outlined"
                color={providerChipColor(l.resource.provider)}
                label={providerName(l.resource.provider)}
              />
              {l.resource.url ? (
                <MuiLink
                  href={l.resource.url}
                  target="_blank"
                  rel="noopener noreferrer"
                  variant="body2"
                  underline="hover"
                  sx={{ flexGrow: 1, overflowWrap: "anywhere" }}
                >
                  {l.resource.title}
                </MuiLink>
              ) : (
                <Typography variant="body2" sx={{ flexGrow: 1, overflowWrap: "anywhere" }}>
                  {l.resource.title}
                </Typography>
              )}
              {l.resource.status && (
                <Chip size="small" color={statusColor(l.resource.status)} label={l.resource.status} />
              )}
              {refreshable(l.resource) && (
                <Tooltip title="Refresh title/status from the source">
                  <IconButton size="small" onClick={() => void refresh(l.resource.id)}>
                    <SyncIcon fontSize="inherit" />
                  </IconButton>
                </Tooltip>
              )}
              <IconButton
                size="small"
                title="Remove reference"
                onClick={() => void detach(l.id)}
                disabled={readOnly}
              >
                <LinkOffIcon fontSize="inherit" />
              </IconButton>
            </Stack>
          ))}
        </Stack>
      )}

      {error && (
        <Typography variant="caption" color="error">
          {error}
        </Typography>
      )}

      {!readOnly && (
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1}>
          <Autocomplete
            freeSolo
            size="small"
            sx={{ flex: 1 }}
            options={hits}
            loading={searching}
            filterOptions={(x) => x} // options are already filtered server-side
            inputValue={input}
            onInputChange={(_, v) => setInput(v)}
            // Selecting a hit attaches it immediately - it's already confirmed to exist.
            onChange={(_, v) => {
              if (v && typeof v !== "string") add(v.input);
            }}
            getOptionLabel={(o) => (typeof o === "string" ? o : o.input)}
            renderOption={(props, o: ResourceSearchResultDto) => (
              <li {...props} key={`${o.resource.provider}:${o.resource.uri}`}>
                <Stack
                  direction="row"
                  spacing={1}
                  sx={{
                    alignItems: "center",
                    minWidth: 0,
                    width: "100%"
                  }}>
                  <Chip
                    size="small"
                    variant="outlined"
                    color={providerChipColor(o.resource.provider)}
                    label={providerName(o.resource.provider)}
                  />
                  <Typography variant="body2" noWrap sx={{ flexGrow: 1 }}>
                    {o.resource.title}
                  </Typography>
                  {o.resource.status && (
                    <Chip size="small" color={statusColor(o.resource.status)} label={o.resource.status} />
                  )}
                </Stack>
              </li>
            )}
            renderInput={(params) => (
              <TextField
                {...params}
                placeholder="Search work items, requirements, Gitea, wiki - or paste any URL..."
                onKeyDown={(e) => {
                  // Enter attaches the raw text - unless the Autocomplete already used the
                  // keypress to select a highlighted option (which attaches via onChange).
                  const handled = (e as unknown as { defaultMuiPrevented?: boolean }).defaultMuiPrevented;
                  if (e.key === "Enter" && !handled && input.trim()) add();
                }}
              />
            )}
          />
          <Button size="small" variant="outlined" disabled={attaching || !input.trim()} onClick={() => add()}>
            Add reference
          </Button>
        </Stack>
      )}
    </>
  );
}
