import { useState } from "react";
import { Button, IconButton, Link as MuiLink, Paper, Stack, Tooltip, Typography } from "@mui/material";
import MenuBookIcon from "@mui/icons-material/MenuBook";
import SyncIcon from "@mui/icons-material/Sync";
import {
  useGetEntityResourcesQuery,
  useGetResourceContentQuery,
  useGetResourceProvidersQuery,
  usePublishRequirementWikiMutation,
  useRefreshResourceMutation,
} from "../../store/api";
import MarkdownView from "../../components/MarkdownView";
import type { FrontendPlugin, RequirementSlotContext } from "../types";

/** The requirement's linked wiki-page reference, if any. */
function useWikiRef(requirementId: number) {
  const { data: references = [] } = useGetEntityResourcesQuery({ subject: "requirements", id: requirementId });
  return references.find((r) => r.resource.provider === "wikijs");
}

/**
 * "Edit on Wiki.js": the server ensures the page exists — created under the project's root
 * node and seeded with the requirement's markdown — links it, and returns the edit URL.
 * Hidden entirely when no wiki provider advertises a public base URL.
 */
function EditOnWikiAction({ requirement }: RequirementSlotContext) {
  const { data: providers = [] } = useGetResourceProvidersQuery(requirement.projectId);
  const wikiRef = useWikiRef(requirement.id);
  const [publishWiki, { isLoading: publishing }] = usePublishRequirementWikiMutation();
  const [error, setError] = useState<string | null>(null);

  if (!providers.find((p) => p.key === "wikijs")?.publicBaseUrl) {
    return null;
  }

  const editOnWiki = () => {
    // Pre-open the tab synchronously (popup blockers demand a direct user gesture), then
    // navigate it once the server has ensured + seeded the page.
    setError(null);
    const wikiTab = window.open("", "_blank");
    publishWiki(requirement.id)
      .unwrap()
      .then((page) => {
        if (wikiTab) wikiTab.location.href = page.editUrl;
      })
      .catch((e: unknown) => {
        wikiTab?.close();
        const data = (e as { data?: unknown })?.data;
        setError(typeof data === "string" ? data : "The wiki couldn't be reached.");
      });
  };

  return (
    <Stack direction="row" spacing={1} alignItems="center">
      {error && (
        <Typography variant="caption" color="error">
          {error}
        </Typography>
      )}
      <Tooltip
        title={
          wikiRef
            ? "Open this requirement's wiki page in the Wiki.js editor"
            : "Create this page in Wiki.js from the requirement's markdown, link it, and open the editor"
        }
      >
        <Button size="small" variant="outlined" startIcon={<MenuBookIcon />} disabled={publishing} onClick={editOnWiki}>
          {publishing ? "Opening…" : "Edit on Wiki.js"}
        </Button>
      </Tooltip>
    </Stack>
  );
}

/** The linked wiki page's live markdown, rendered inline. */
function WikiPageView({ requirement }: RequirementSlotContext) {
  const wikiRef = useWikiRef(requirement.id);
  const [refresh] = useRefreshResourceMutation();
  const { data: content, isFetching } = useGetResourceContentQuery(wikiRef?.resource.id ?? 0, {
    skip: !wikiRef,
  });

  return (
    <Paper variant="outlined" sx={{ p: 2, minHeight: 160, bgcolor: "board.bucket" }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1}>
        <Typography variant="caption" color="text.secondary">
          Live from Wiki.js
          {content?.updatedAt ? ` · updated ${new Date(content.updatedAt).toLocaleString()}` : ""}
        </Typography>
        <Stack direction="row" spacing={1} alignItems="center">
          {wikiRef && (
            <Tooltip title="Re-sync the cached page title">
              <IconButton size="small" onClick={() => void refresh(wikiRef.resource.id)}>
                <SyncIcon fontSize="inherit" />
              </IconButton>
            </Tooltip>
          )}
          {wikiRef?.resource.url && (
            <MuiLink href={wikiRef.resource.url} target="_blank" rel="noopener noreferrer" variant="caption">
              Open on wiki
            </MuiLink>
          )}
        </Stack>
      </Stack>
      {isFetching ? (
        <Typography variant="body2" color="text.secondary">
          Loading wiki page…
        </Typography>
      ) : content ? (
        <MarkdownView>{content.body}</MarkdownView>
      ) : (
        <Typography variant="body2" color="text.secondary">
          The wiki page couldn't be loaded — is the wiki running?
        </Typography>
      )}
    </Paper>
  );
}

const wikijsPlugin: FrontendPlugin = {
  key: "wikijs",
  chipColor: "info",
  RequirementAction: EditOnWikiAction,
  requirementTab: {
    id: "wiki",
    label: "Wiki page",
    usePresence: ({ requirement }) => {
      // Requires both a linked page AND the backend plugin being enabled for this
      // project (a disabled wikijs plugin disappears from the providers list).
      const { data: providers = [] } = useGetResourceProvidersQuery(requirement.projectId);
      const wikiRef = useWikiRef(requirement.id);
      const available = Boolean(wikiRef) && providers.some((p) => p.key === "wikijs");
      return { show: available, preferred: available };
    },
    View: WikiPageView,
  },
};

export default wikijsPlugin;
