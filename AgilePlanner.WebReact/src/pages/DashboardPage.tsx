import { useState } from "react";
import { Link as RouterLink, useNavigate } from "react-router-dom";
import {
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  ListSubheader,
  Paper,
  Snackbar,
  Stack,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import LaunchIcon from "@mui/icons-material/Launch";
import StarIcon from "@mui/icons-material/Star";
import StarBorderIcon from "@mui/icons-material/StarBorder";
import {
  useGetMeQuery,
  useGetMembersQuery,
  useGetMyCardsQuery,
  useGetProjectCardsQuery,
  useGetProjectsQuery,
  useGetSprintsQuery,
  useSetProjectFavoriteMutation,
} from "../store/api";
import { cardPath, cardRef, projectTypeLabel } from "../labels";
import CardTypeChip from "../components/CardTypeChip";
import { projectFeatures } from "../features";
import { projectBoardPath } from "../boards";
import { ProjectRole, type CardDto, type ProjectDto } from "../types";
import ActiveSprintProgress from "../components/ActiveSprintProgress";
import CreateProjectDialog from "../components/CreateProjectDialog";
import UserAvatar from "../components/UserAvatar";
import SlotHost from "../components/SlotHost";
import { CoreSlots, type DashboardSlotContext } from "../plugin-sdk/coreSlots";
import { formatDate } from "../format";
import { i18n } from "../i18n";
import { useTranslation } from "react-i18next";

/**
 * The greeting for the time of day. The name goes inside the phrase rather than after it, so a
 * translation can put it where its language does.
 */
function greeting(name: string): string {
  const h = new Date().getHours();
  if (h < 12) {
    return name ? i18n.t("dashboard.greeting.morningName", { name }) : i18n.t("dashboard.greeting.morning");
  }
  if (h < 18) {
    return name ? i18n.t("dashboard.greeting.afternoonName", { name }) : i18n.t("dashboard.greeting.afternoon");
  }
  return name ? i18n.t("dashboard.greeting.eveningName", { name }) : i18n.t("dashboard.greeting.evening");
}

/** Containers and markers aren't "work items" for the purposes of a count - driven by the
 * type's capability so custom types are counted correctly. */
const isWorkItem = (c: CardDto) => c.schedulable;

/**
 * Home: the project list on the left (starting with an "All projects" summary of your own
 * work), and the selected project's stats on the right with one button into it. This is
 * also where projects and programs are created - there's no separate Projects page.
 */
export default function DashboardPage() {
  const { t } = useTranslation();
  const { data: me } = useGetMeQuery();
  const { data: projects = [] } = useGetProjectsQuery();
  const { data: myCards = [] } = useGetMyCardsQuery();

  // System admins hold both creator permissions implicitly.
  const canCreateProject = me?.isSystemAdmin || me?.isProjectCreator;
  const canCreateProgram = me?.isSystemAdmin || me?.isProgramCreator;
  const [creating, setCreating] = useState<"project" | "program" | null>(null);
  // Survives the create dialog, which closes before this can be shown.
  const [notice, setNotice] = useState<string | null>(null);

  // "all" is the personal summary; otherwise a specific project's detail.
  const [selectedId, setSelectedId] = useState<number | "all">("all");
  const selected = selectedId === "all" ? null : projects.find((p) => p.id === selectedId) ?? null;

  const firstName = me?.firstName || me?.username || "";
  const myOpen = myCards.filter((c) => !c.completedAt);
  // Favorites lift out of the other groups rather than appearing twice.
  const favorites = projects.filter((p) => p.isFavorite);
  const myProjects = projects.filter((p) => p.myRole != null);
  const myUnstarred = myProjects.filter((p) => !p.isFavorite);
  // Public projects you can read but aren't a member of - visible, but not "yours".
  const otherProjects = projects.filter((p) => p.myRole == null && !p.isFavorite);

  return (
    <Box>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "flex-start",
          flexWrap: "wrap",
          gap: 1,
          mb: 2
        }}>
        <Box>
          <Typography variant="h4">
            {greeting(firstName)}
          </Typography>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {formatDate(new Date(), "weekdayMonthDay")}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1}>
          {canCreateProgram && (
            <Button variant="outlined" startIcon={<AccountBalanceIcon />} onClick={() => setCreating("program")}>
              {t("projects.create.newProgram")}
            </Button>
          )}
          {canCreateProject && (
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating("project")}>
              {t("projects.create.newProject")}
            </Button>
          )}
        </Stack>
      </Stack>

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "300px minmax(0, 1fr)" }, gap: 2, alignItems: "start" }}>
        {/* Project list: the personal summary, then your projects, then anything else
            visible - so "All projects" reads as the heading for the group under it. */}
        <Paper variant="outlined" sx={{ maxHeight: { md: "calc(100vh - 200px)" }, overflowY: "auto" }}>
          <List dense disablePadding>
            <ListItemButton selected={selectedId === "all"} onClick={() => setSelectedId("all")} sx={{ py: 1 }}>
              <ListItemText
                primary={<Typography sx={{
                  fontWeight: 600
                }}>{t("dashboard.allProjects")}</Typography>}
                secondary={t("dashboard.workAcross", { count: myProjects.length })}
              />
            </ListItemButton>

            <ProjectGroup
              label={t("dashboard.groups.favorites")}
              projects={favorites}
              selectedId={selectedId}
              onSelect={setSelectedId}
            />
            <ProjectGroup
              label={t("dashboard.groups.mine")}
              projects={myUnstarred}
              selectedId={selectedId}
              onSelect={setSelectedId}
              emptyText={
                projects.length === 0
                  ? t("dashboard.groups.noProjects")
                  : myProjects.length === 0
                    ? t("dashboard.groups.notAMember")
                    : undefined
              }
            />
            <ProjectGroup
              label={t("dashboard.groups.others")}
              projects={otherProjects}
              selectedId={selectedId}
              onSelect={setSelectedId}
            />
          </List>
        </Paper>

        {selected ? (
          <ProjectDetail project={selected} myOpen={myOpen} />
        ) : (
          <AllProjectsSummary projects={projects} myProjects={myProjects} myOpen={myOpen} />
        )}
      </Box>

      {creating && (
        <CreateProjectDialog
          asProgram={creating === "program"}
          onClose={() => setCreating(null)}
          onCreated={(id, notice) => {
            setSelectedId(id);
            setNotice(notice);
          }}
        />
      )}

      {/* Shown here rather than in the dialog, which closes the moment this is known. Only ever
          set when the project did not get the key that was asked for - a key taken in the seconds
          the dialog was open, which the check inside it cannot rule out. */}
      <Snackbar
        open={notice != null}
        autoHideDuration={6000}
        onClose={() => setNotice(null)}
        message={notice}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />

      <SlotHost<DashboardSlotContext> slot={CoreSlots.DashboardPanel} context={{}} />
    </Box>
  );
}

/** The star that pins a project to the Favorited section. */
function FavoriteToggle({ project }: { project: ProjectDto }) {
  const [setFavorite, { isLoading }] = useSetProjectFavoriteMutation();
  const { t } = useTranslation();
  const label = project.isFavorite
    ? t("dashboard.favorite.removeNamed", { name: project.name })
    : t("dashboard.favorite.addNamed", { name: project.name });
  return (
    <Tooltip title={project.isFavorite ? t("dashboard.favorite.remove") : t("dashboard.favorite.add")}>
      {/* Span keeps the tooltip working while the button is disabled mid-request. */}
      <span>
        <IconButton
          size="small"
          disabled={isLoading}
          aria-label={label}
          onClick={() => {
            void setFavorite({ id: project.id, favorite: !project.isFavorite });
          }}
        >
          {project.isFavorite ? (
            <StarIcon fontSize="small" sx={{ color: "warning.main" }} />
          ) : (
            <StarBorderIcon fontSize="small" />
          )}
        </IconButton>
      </span>
    </Tooltip>
  );
}

/**
 * A labelled section of the project list. Renders nothing when empty unless `emptyText`
 * is given, so the "Other projects" heading only appears when there are any.
 */
function ProjectGroup({
  label,
  projects,
  selectedId,
  onSelect,
  emptyText,
}: {
  label: string;
  projects: ProjectDto[];
  selectedId: number | "all";
  onSelect: (id: number) => void;
  emptyText?: string;
}) {
  const { t } = useTranslation();
  if (projects.length === 0 && !emptyText) return null;

  return (
    <>
      <ListSubheader
        component="div"
        sx={{
          lineHeight: "30px",
          fontSize: 11,
          fontWeight: 700,
          letterSpacing: 0.8,
          textTransform: "uppercase",
          color: "primary.main",
          // Opaque, not a translucent overlay: these stick while the list scrolls, and rows
          // would otherwise show through them.
          bgcolor: (t) => (t.palette.mode === "light" ? t.palette.grey[100] : t.palette.grey[900]),
          borderTop: 1,
          borderBottom: 1,
          borderColor: "divider",
        }}
      >
        {label}
      </ListSubheader>
      {projects.length === 0 ? (
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            px: 2,
            py: 1
          }}>
          {emptyText}
        </Typography>
      ) : (
        projects.map((p) => (
          <ListItem
            key={p.id}
            disablePadding
            // Sits outside the button so starring or opening doesn't also select the row.
            secondaryAction={
              <Stack direction="row" spacing={0.25} sx={{
                alignItems: "center"
              }}>
                <FavoriteToggle project={p} />
                <Tooltip title={t("dashboard.openProject")}>
                  <IconButton
                    edge="end"
                    size="small"
                    component={RouterLink}
                    to={`/projects/${p.id}`}
                    aria-label={t("dashboard.openNamed", { name: p.name })}
                  >
                    <LaunchIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              </Stack>
            }
          >
            <ListItemButton selected={selectedId === p.id} onClick={() => onSelect(p.id)} sx={{ py: 1 }}>
              <ListItemText
                primary={
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <Chip size="small" variant="outlined" label={p.key} />
                    <Typography noWrap sx={{
                      fontWeight: 600
                    }}>
                      {p.name}
                    </Typography>
                  </Stack>
                }
                secondary={`${projectTypeLabel(p.type)}${p.myRole == null ? ` · ${t("dashboard.readOnly")}` : ""}`}
              />
            </ListItemButton>
          </ListItem>
        ))
      )}
    </>
  );
}

/** The personal view: totals across every project you're a member of, plus your open work. */
function AllProjectsSummary({
  projects,
  myProjects,
  myOpen,
}: {
  projects: ProjectDto[];
  myProjects: ProjectDto[];
  myOpen: CardDto[];
}) {
  const navigate = useNavigate();
  const { t } = useTranslation();
  const myOpenPoints = myOpen.reduce((s, c) => s + (c.storyPoints ?? 0), 0);

  // Group assigned tasks by project so multi-project work stays readable.
  const byProject = projects
    .map((p) => ({ project: p, cards: myOpen.filter((c) => c.projectId === p.id) }))
    .filter((g) => g.cards.length > 0);

  const openCard = (c: CardDto) => navigate(c.boardId ? projectBoardPath(c.projectId) : `/projects/${c.projectId}`);

  return (
    <Stack spacing={2}>
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(3, 1fr)" }, gap: 1.5 }}>
        <Stat label={t("dashboard.stats.projects")} value={String(myProjects.length)} />
        <Stat label={t("dashboard.stats.yourOpenItems")} value={String(myOpen.length)} />
        <Stat label={t("dashboard.stats.yourOpenPoints")} value={String(myOpenPoints)} />
      </Box>

      <Card>
        <CardContent sx={{ py: 1.5, "&:last-child": { pb: 1.5 } }}>
          <Typography variant="h6" gutterBottom>
            {t("dashboard.assigned.title")}
          </Typography>
          {myOpen.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              {t("dashboard.assigned.none")}
            </Typography>
          ) : (
            byProject.map(({ project, cards }) => (
              <List
                key={project.id}
                dense
                disablePadding
                subheader={
                  <ListSubheader component="div" disableGutters sx={{ lineHeight: "28px", bgcolor: "transparent" }}>
                    {project.key} · {project.name}
                  </ListSubheader>
                }
              >
                {cards.map((c) => (
                  <ListItem key={c.id} disablePadding disableGutters>
                    <ListItemButton onClick={() => openCard(c)} sx={{ py: 0.25 }}>
                      <CardTypeChip card={c} sx={{ mr: 1, minWidth: 64 }} />
                      <Typography
                        variant="caption"
                        sx={{
                          color: "text.secondary",
                          mr: 1,
                          whiteSpace: "nowrap"
                        }}>
                        {cardRef(c)}
                      </Typography>
                      <ListItemText
                        primary={c.title}
                        secondary={c.epicTitle ?? undefined}
                        slotProps={{ primary: { variant: "body2", noWrap: true }, secondary: { variant: "caption", noWrap: true } }}
                      />
                      {c.storyPoints != null && <Chip size="small" variant="outlined" label={t("dashboard.points", { count: c.storyPoints })} sx={{ ml: 1 }} />}
                    </ListItemButton>
                  </ListItem>
                ))}
              </List>
            ))
          )}
        </CardContent>
      </Card>
    </Stack>
  );
}

/** One project's stats, with a single button into it. */
function ProjectDetail({ project, myOpen }: { project: ProjectDto; myOpen: CardDto[] }) {
  const { data: cards = [] } = useGetProjectCardsQuery(project.id);
  const { data: sprints = [] } = useGetSprintsQuery(project.id);
  const { data: members = [] } = useGetMembersQuery(project.id);
  const { t } = useTranslation();

  const isAdmin = project.myRole === ProjectRole.Admin;
  const features = projectFeatures(project);
  const activeSprint = sprints.find((s) => s.isActive);

  const work = cards.filter(isWorkItem);
  const open = work.filter((c) => !c.completedAt);
  const mine = myOpen.filter((c) => c.projectId === project.id);

  return (
    <Stack spacing={2}>
      <Paper variant="outlined" sx={{ p: 2.5 }}>
        <Stack
          direction="row"
          sx={{
            justifyContent: "space-between",
            alignItems: "flex-start",
            flexWrap: "wrap",
            gap: 1
          }}>
          <Box sx={{ minWidth: 0 }}>
            <Stack
              direction="row"
              spacing={1}
              sx={{
                alignItems: "center",
                flexWrap: "wrap"
              }}>
              <Typography variant="h5" sx={{ overflowWrap: "anywhere" }}>
                {project.name}
              </Typography>
              <Chip size="small" variant="outlined" label={project.key} />
              <Chip size="small" label={projectTypeLabel(project.type)} />
              {isAdmin && <Chip size="small" color="primary" variant="outlined" label={t("projects.roles.admin")} />}
              {project.isPublic && <Chip size="small" variant="outlined" label={t("dashboard.chips.public")} />}
              {project.myRole == null && <Chip size="small" label={t("dashboard.chips.readOnly")} />}
            </Stack>
            {project.description && (
              <Typography
                variant="body2"
                sx={{
                  color: "text.secondary",
                  mt: 0.5
                }}>
                {project.description}
              </Typography>
            )}
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {t("dashboard.created", { date: formatDate(project.createdAt) })}
            </Typography>
          </Box>
          {/* One way in: programs redirect from here to their timeline, projects land on
              planning - so a single link is right for both. */}
          <Button
            variant="contained"
            startIcon={<LaunchIcon />}
            component={RouterLink}
            to={`/projects/${project.id}`}
          >
            {t("dashboard.openProject")}
          </Button>
        </Stack>
      </Paper>

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(3, 1fr)" }, gap: 1.5 }}>
        <Stat label={t("dashboard.stats.openItems")} value={String(open.length)} />
        <Stat label={t("dashboard.stats.completed")} value={String(work.length - open.length)} />
        <Stat label={t("dashboard.stats.yourOpenItems")} value={String(mine.length)} />
      </Box>

      {features.sprints && (
        <Paper variant="outlined" sx={{ p: 2 }}>
          {activeSprint ? (
            <ActiveSprintProgress sprint={activeSprint} />
          ) : (
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {t("dashboard.noActiveSprint")}
            </Typography>
          )}
        </Paper>
      )}

      {mine.length > 0 && (
        <Card>
          <CardContent sx={{ py: 1.5, "&:last-child": { pb: 1.5 } }}>
            <Typography variant="h6" gutterBottom>
              {t("dashboard.yourTasksHere")}
            </Typography>
            <List dense disablePadding>
              {mine.map((c) => (
                <ListItem key={c.id} disablePadding disableGutters>
                  <ListItemButton component={RouterLink} to={cardPath(c)} sx={{ py: 0.25 }}>
                    <CardTypeChip card={c} sx={{ mr: 1, minWidth: 64 }} />
                    <Typography
                      variant="caption"
                      sx={{
                        color: "text.secondary",
                        mr: 1,
                        whiteSpace: "nowrap"
                      }}>
                      {cardRef(c)}
                    </Typography>
                    <ListItemText primary={c.title} slotProps={{ primary: { variant: "body2", noWrap: true } }} />
                    {c.storyPoints != null && <Chip size="small" variant="outlined" label={t("dashboard.points", { count: c.storyPoints })} sx={{ ml: 1 }} />}
                  </ListItemButton>
                </ListItem>
              ))}
            </List>
          </CardContent>
        </Card>
      )}

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="subtitle2" gutterBottom>
          {t("dashboard.members.title")}
        </Typography>
        <Stack direction="row" spacing={0.75} useFlexGap sx={{
          flexWrap: "wrap"
        }}>
          {members.map((m) => (
            <UserAvatar key={m.userId} name={m.displayName} imageUrl={m.profileImageUrl} size={30} />
          ))}
          {members.length === 0 && (
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {t("dashboard.members.none")}
            </Typography>
          )}
        </Stack>
      </Paper>
    </Stack>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <Paper variant="outlined" sx={{ px: 2, py: 1 }}>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {label}
      </Typography>
      <Typography variant="h6">{value}</Typography>
    </Paper>
  );
}
