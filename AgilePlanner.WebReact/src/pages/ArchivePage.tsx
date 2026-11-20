import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  Alert,
  Badge,
  Box,
  Button,
  Chip,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  MenuItem,
  Paper,
  Snackbar,
  Stack,
  Tab,
  Tabs,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import BarChartIcon from "@mui/icons-material/BarChart";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import RestoreFromTrashIcon from "@mui/icons-material/RestoreFromTrash";
import {
  useGetArchiveQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
  useRestoreCardMutation,
} from "../store/api";
import { SprintStatus, type CardDto, type SprintDto } from "../types";
import { canEditProject } from "../permissions";
import { cardPath, cardRef } from "../labels";
import { apiErrorMessage } from "../apiError";
import { formatDate, timeAgo } from "../format";
import { parseDay } from "../components/timeline/dates";
import { useCloneCard } from "../hooks/useCloneCard";
import ArchivedCardDialog from "../components/ArchivedCardDialog";
import CardTypeChip from "../components/CardTypeChip";
import UserAvatar from "../components/UserAvatar";
import {
  archiveFacets,
  archiveHealth,
  emptyArchiveOptions,
  filterSortArchive,
  isFiltering,
  type ArchiveBrowseOptions,
  type ArchiveSortKey,
  type ArchiveWhen,
} from "../archiveBrowse";
import { sprintAmounts } from "../sprintBrowse";

type ArchiveTab = "closed" | "deleted" | "sprints";
const TABS: ArchiveTab[] = ["closed", "deleted", "sprints"];

// Two parsers because the tabs show two kinds of date: when a card closed is an instant, while a
// sprint's start and end are calendar days stored at UTC midnight (components/timeline/dates.ts).
const fmtDate = (d?: string | null) => (d ? formatDate(d) : null);
const fmtDay = (d?: string | null) => (d ? formatDate(parseDay(d)) : null);

/**
 * The Archive: work that has left the board, and what can be brought back.
 *
 * Replaces a page that showed completed sprints and called that the archive - work closed outside a
 * sprint appeared nowhere, and deleted cards were unreachable by every query in the codebase while
 * the settings page promised they were "recoverable". See Specs/ArchivePage.md.
 */
export default function ArchivePage() {
  const projectId = Number(useParams().projectId);
  const [params, setParams] = useSearchParams();
  const { data: project } = useGetProjectQuery(projectId);
  const { t } = useTranslation();

  const tab = (TABS.includes(params.get("tab") as ArchiveTab) ? params.get("tab") : "closed") as ArchiveTab;
  const setTab = (next: ArchiveTab) => {
    // Only a non-default tab reaches the URL, so a plain Archive link stays plain - and a link to
    // the Deleted tab survives being pasted into chat.
    const q = new URLSearchParams(params);
    if (next === "closed") q.delete("tab");
    else q.set("tab", next);
    setParams(q, { replace: true });
  };

  // The deleted count drives the tab badge, so it is fetched whichever tab is open. It is small.
  const { data: deleted = [] } = useGetArchiveQuery({ projectId, scope: "deleted" });

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">{t("archive.title")}</Typography>
        {project.enableReports && (
          <Button startIcon={<BarChartIcon />} component={RouterLink} to={`/projects/${projectId}/reports`}>
            {t("archive.reports")}
          </Button>
        )}
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("archive.intro")}
      </Typography>

      <Tabs
        value={tab}
        onChange={(_, v) => setTab(v)}
        variant="scrollable"
        allowScrollButtonsMobile
        sx={{ borderBottom: 1, borderColor: "divider", mb: 3 }}
      >
        <Tab value="closed" label={t("archive.tabs.closed")} />
        <Tab
          value="deleted"
          label={
            <Badge badgeContent={deleted.length} color="default" sx={{ pr: deleted.length ? 2 : 0 }}>
              {t("archive.tabs.deleted")}
            </Badge>
          }
        />
        {/* A project without sprints has nothing to show here, but still has an Archive. */}
        {project.enableSprints && <Tab value="sprints" label={t("archive.tabs.sprints")} />}
      </Tabs>

      {tab === "closed" && <ClosedTab projectId={projectId} canEdit={canEditProject(project)} />}
      {tab === "deleted" && (
        <DeletedTab
          cards={deleted}
          canEdit={canEditProject(project)}
          archivingOn={project.effectiveArchiveDeletedCards}
        />
      )}
      {tab === "sprints" && project.enableSprints && <SprintsTab projectId={projectId} />}
    </Box>
  );
}

/** Shared toolbar + list for the two card tabs - the same questions asked of the same shape. */
function ArchiveList({
  cards,
  emptyMessage,
  showSprintColumn,
  renderAction,
  renderMeta,
  onOpen,
}: {
  cards: CardDto[];
  emptyMessage: string;
  showSprintColumn?: boolean;
  renderAction?: (card: CardDto) => React.ReactNode;
  renderMeta: (card: CardDto) => string;
  /** How a row opens. Deleted cards have no card page to send anyone to - every ordinary card
   * query filters them out - so that tab supplies a read-only viewer instead. */
  onOpen: (card: CardDto) => void;
}) {
  const [o, setO] = useState<ArchiveBrowseOptions>(emptyArchiveOptions);
  const { t } = useTranslation();
  const set = (patch: Partial<ArchiveBrowseOptions>) => setO((prev) => ({ ...prev, ...patch }));

  const facets = useMemo(() => archiveFacets(cards), [cards]);
  const health = useMemo(() => archiveHealth(cards), [cards]);
  const shown = useMemo(() => filterSortArchive(cards, o), [cards, o]);

  if (cards.length === 0) {
    return (
      <Typography variant="body2" sx={{
        color: "text.secondary"
      }}>
        {emptyMessage}
      </Typography>
    );
  }

  return (
    <Box>
      <Stack
        direction="row"
        spacing={1}
        useFlexGap
        sx={{
          flexWrap: "wrap",
          mb: 1.5
        }}>
        <TextField
          size="small"
          placeholder={t("archive.filter.search")}
          value={o.search}
          onChange={(e) => set({ search: e.target.value })}
          sx={{ minWidth: 180, flexGrow: 1 }}
        />
        <TextField
          select
          size="small"
          label={t("archive.filter.type")}
          value={o.type}
          onChange={(e) => set({ type: e.target.value })}
          sx={{ minWidth: 120 }}
        >
          <MenuItem value="">{t("archive.filter.anyType")}</MenuItem>
          {facets.types.map((type) => (
            <MenuItem key={type.id} value={String(type.id)}>
              {type.name}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("archive.filter.assignee")}
          value={o.assignee}
          onChange={(e) => set({ assignee: e.target.value })}
          sx={{ minWidth: 140 }}
        >
          <MenuItem value="">{t("archive.filter.anyone")}</MenuItem>
          {facets.assignees.map((a) => (
            <MenuItem key={a} value={a}>
              {a}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("archive.filter.when")}
          value={o.when}
          onChange={(e) => set({ when: e.target.value as ArchiveWhen })}
          sx={{ minWidth: 140 }}
        >
          <MenuItem value="any">{t("archive.filter.anyTime")}</MenuItem>
          <MenuItem value="month">{t("archive.filter.month")}</MenuItem>
          <MenuItem value="quarter">{t("archive.filter.quarter")}</MenuItem>
          <MenuItem value="year">{t("archive.filter.year")}</MenuItem>
        </TextField>
        <TextField
          select
          size="small"
          label={t("archive.filter.sort")}
          value={o.sort}
          onChange={(e) => set({ sort: e.target.value as ArchiveSortKey })}
          sx={{ minWidth: 130 }}
        >
          <MenuItem value="when">{t("archive.filter.sortDate")}</MenuItem>
          <MenuItem value="ref">{t("archive.filter.sortRef")}</MenuItem>
          <MenuItem value="title">{t("archive.filter.sortTitle")}</MenuItem>
          <MenuItem value="points">{t("archive.filter.sortPoints")}</MenuItem>
          <MenuItem value="assignee">{t("archive.filter.sortAssignee")}</MenuItem>
        </TextField>
      </Stack>

      <Stack
        direction="row"
        spacing={2}
        useFlexGap
        sx={{
          flexWrap: "wrap",
          mb: 2,
          alignItems: "baseline"
        }}>
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {t("archive.count", { count: health.total })}
          {isFiltering(o) && ` · ${t("archive.showing", { count: shown.length })}`}
        </Typography>
        <Typography
          variant="body2"
          onClick={() => set({ when: o.when === "month" ? "any" : "month" })}
          sx={{
            color: "text.secondary",
            cursor: "pointer"
          }}>
          {t("archive.health.recent", { count: health.recent })}
        </Typography>
        {showSprintColumn && (
          <Typography
            variant="body2"
            color={health.neverInSprint ? "warning.main" : "text.secondary"}
            sx={{ cursor: "pointer" }}
            onClick={() => set({ neverInSprint: !o.neverInSprint })}
          >
            {t("archive.health.neverInSprint", { count: health.neverInSprint })}
          </Typography>
        )}
      </Stack>

      {shown.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography gutterBottom sx={{
            color: "text.secondary"
          }}>
            {t("archive.noneMatch", { count: cards.length })}
          </Typography>
          <Button size="small" onClick={() => setO(emptyArchiveOptions)}>
            {t("archive.clearFilters")}
          </Button>
        </Paper>
      ) : (
        <Paper variant="outlined">
          <List dense disablePadding>
            {shown.map((c) => (
              <ListItem
                key={c.id}
                disableGutters
                disablePadding
                divider
                secondaryAction={renderAction?.(c)}
              >
                <ListItemButton onClick={() => onOpen(c)} sx={{ pr: renderAction ? 12 : 2 }}>
                  <CardTypeChip card={c} sx={{ mr: 1, minWidth: 64 }} />
                  <ListItemText
                    primary={c.title}
                    secondary={renderMeta(c)}
                    slotProps={{ primary: { variant: "body2", noWrap: true }, secondary: { variant: "caption" } }}
                  />
                  {c.storyPoints != null && (
                    <Chip size="small" variant="outlined" label={t("archive.points", { count: c.storyPoints })} sx={{ ml: 1 }} />
                  )}
                  {c.assignedUserName && (
                    <Box sx={{ ml: 1 }}>
                      <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />
                    </Box>
                  )}
                </ListItemButton>
              </ListItem>
            ))}
          </List>
        </Paper>
      )}
    </Box>
  );
}

/** Everything completed, whether or not it ever belonged to a sprint. */
function ClosedTab({ projectId, canEdit }: { projectId: number; canEdit: boolean }) {
  const navigate = useNavigate();
  const { t } = useTranslation();
  const { data: cards = [], isLoading } = useGetArchiveQuery({ projectId, scope: "closed" });
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { clone, cloning } = useCloneCard(projectId);
  const [snack, setSnack] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const sprintName = useMemo(() => {
    const byId = new Map(sprints.map((s) => [s.id, s.name]));
    return (id: number) => byId.get(id) ?? t("archive.sprintFallback", { id });
  }, [sprints, t]);

  // Clone mints a NEW card in the backlog; the finished original stays untouched so sprint history
  // and reports keep telling the truth. That is a different act from restoring a deleted card,
  // which brings the original back with its ref and history intact.
  const cloneCard = async (card: CardDto) => {
    setError(null);
    try {
      await clone(card);
      setSnack(t("archive.card.cloned", { title: card.title }));
    } catch (e) {
      setError(apiErrorMessage(e, t("archive.card.cloneFailed")));
    }
  };

  if (isLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  return (
    <>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      <ArchiveList
        cards={cards}
        showSprintColumn
        // A closed card is still a live card, so its own page works.
        onOpen={(c) => navigate(cardPath(c))}
        emptyMessage={t("archive.closed.empty")}
        renderMeta={(c) =>
          [
            cardRef(c),
            c.sprintId != null ? sprintName(c.sprintId) : t("archive.closed.neverInSprint"),
            c.completedAt ? t("archive.closed.closedOn", { date: fmtDate(c.completedAt) }) : null,
          ]
            .filter(Boolean)
            .join(" · ")
        }
        renderAction={
          canEdit
            ? (c) => (
                <Tooltip title={t("archive.card.clone")}>
                  <span>
                    {/* Named on the button: the tooltip's name lands on the span around it. */}
                    <IconButton
                      edge="end"
                      size="small"
                      disabled={cloning}
                      onClick={() => cloneCard(c)}
                      aria-label={t("archive.card.cloneNamed", { ref: cardRef(c) })}
                    >
                      <ContentCopyIcon fontSize="small" />
                    </IconButton>
                  </span>
                </Tooltip>
              )
            : undefined
        }
      />
      <Snackbar
        open={snack != null}
        autoHideDuration={4000}
        onClose={() => setSnack(null)}
        message={snack}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </>
  );
}

/** Soft-deleted cards, and the restore this app has always promised. */
function DeletedTab({
  cards,
  canEdit,
  archivingOn,
}: {
  // The cards come from the parent, which already fetches them for the tab badge - fetching the
  // same list twice to save passing it down would be a strange trade.
  cards: CardDto[];
  canEdit: boolean;
  archivingOn: boolean;
}) {
  const [restore, { isLoading: restoring }] = useRestoreCardMutation();
  const { t } = useTranslation();
  const [snack, setSnack] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  // A deleted card has no page to open: every ordinary card query filters it out, so /cards/{ref}
  // answers "This item couldn't be loaded". The read-only viewer takes the card it already has.
  const [viewing, setViewing] = useState<CardDto | null>(null);

  const restoreCard = async (card: CardDto) => {
    setError(null);
    try {
      await restore(card.id).unwrap();
      setSnack(t("archive.deleted.restored", { ref: cardRef(card) }));
    } catch (e) {
      setError(apiErrorMessage(e, t("archive.deleted.restoreFailed")));
    }
  };

  return (
    <>
      {!archivingOn && (
        // "Nothing here" and "this project throws work away" must not look identical.
        <Alert severity="warning" sx={{ mb: 2 }}>
          {t("archive.deleted.permanent")}
        </Alert>
      )}
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      <ArchiveList
        cards={cards}
        onOpen={setViewing}
        emptyMessage={archivingOn ? t("archive.deleted.empty") : t("archive.deleted.emptyPermanent")}
        renderMeta={(c) =>
          [
            cardRef(c),
            // No name for rows deleted before the audit trail existed: say "deleted" plainly
            // rather than attributing it to someone who may not have done it.
            c.deletedByName ? t("archive.deleted.by", { name: c.deletedByName }) : t("archive.deleted.plain"),
            c.deletedAt ? timeAgo(c.deletedAt) : null,
          ]
            .filter(Boolean)
            .join(" · ")
        }
        renderAction={
          canEdit
            ? (c) => (
                <Tooltip title={t("archive.deleted.restore")}>
                  <span>
                    {/* Named on the button: the tooltip's name lands on the span around it. */}
                    <IconButton
                      edge="end"
                      size="small"
                      disabled={restoring}
                      onClick={() => restoreCard(c)}
                      aria-label={t("archive.deleted.restoreNamed", { ref: cardRef(c) })}
                    >
                      <RestoreFromTrashIcon fontSize="small" />
                    </IconButton>
                  </span>
                </Tooltip>
              )
            : undefined
        }
      />
      {/* Read-only, and no clone action: cloning a deleted card would mint a copy while the
          original sits one button away, waiting to be restored with its ref and history. */}
      {viewing && <ArchivedCardDialog card={viewing} cloning={false} onClose={() => setViewing(null)} />}

      <Snackbar
        open={snack != null}
        autoHideDuration={4000}
        onClose={() => setSnack(null)}
        message={snack}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </>
  );
}

/**
 * An index into the sprint pages, not a copy of their contents. A sprint has a real page with its
 * own filters (Specs/SprintsPage.md), so listing every card again here would be a second, worse
 * version of it, and cost a fetch per sprint.
 */
function SprintsTab({ projectId }: { projectId: number }) {
  const { data: sprints = [], isLoading } = useGetSprintsQuery(projectId);
  const [search, setSearch] = useState("");
  const navigate = useNavigate();
  const { t } = useTranslation();

  const completed = useMemo(() => {
    const q = search.trim().toLowerCase();
    return sprints
      .filter((s) => s.status === SprintStatus.Completed)
      .filter((s) => !q || `${s.name} ${s.goal ?? ""}`.toLowerCase().includes(q))
      .sort((a, b) => (Date.parse(b.completedAt ?? b.endDate ?? "") || 0) - (Date.parse(a.completedAt ?? a.endDate ?? "") || 0));
  }, [sprints, search]);

  if (isLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (sprints.filter((s) => s.status === SprintStatus.Completed).length === 0) {
    return (
      <Typography sx={{
        color: "text.secondary"
      }}>{t("archive.sprints.none")}</Typography>
    );
  }

  return (
    <Box>
      <TextField
        size="small"
        placeholder={t("archive.sprints.search")}
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        sx={{ minWidth: 220, mb: 2 }}
      />
      {completed.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("archive.sprints.noMatch")}</Typography>
      ) : (
        <Paper variant="outlined">
          <List dense disablePadding>
            {completed.map((s) => (
              <SprintRow key={s.id} sprint={s} onOpen={() => navigate(`/projects/${projectId}/sprints/${s.id}`)} />
            ))}
          </List>
        </Paper>
      )}
    </Box>
  );
}

function SprintRow({ sprint, onOpen }: { sprint: SprintDto; onOpen: () => void }) {
  const { t } = useTranslation();
  const { done, total } = sprintAmounts(sprint, "points");
  const range =
    sprint.startDate || sprint.endDate
      ? t("archive.sprints.dates", { start: fmtDay(sprint.startDate) ?? "-", end: fmtDay(sprint.endDate) ?? "-" })
      : t("archive.sprints.noDates");

  return (
    <ListItem disableGutters disablePadding divider>
      <ListItemButton onClick={onOpen}>
        <ListItemText
          primary={sprint.name}
          secondary={[range, t("archive.sprints.items", { count: sprint.itemCount }), sprint.goal]
            .filter(Boolean)
            .join(" · ")}
          slotProps={{ primary: { sx: { fontWeight: 600 } }, secondary: { variant: "caption" } }}
        />
        <Chip size="small" variant="outlined" label={t("archive.sprints.points", { done, total })} />
      </ListItemButton>
    </ListItem>
  );
}
