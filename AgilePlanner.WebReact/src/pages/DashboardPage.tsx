import { Link as RouterLink, useNavigate } from "react-router-dom";
import {
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  ListSubheader,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import {
  useGetBoardsByProjectQuery,
  useGetMeQuery,
  useGetMyCardsQuery,
  useGetProjectsQuery,
  useGetSprintsQuery,
} from "../store/api";
import { cardRef, cardTypeColor, cardTypeLabel, projectTypeLabel } from "../labels";
import type { CardDto, ProjectDto } from "../types";
import ActiveSprintProgress from "../components/ActiveSprintProgress";

function greeting(): string {
  const h = new Date().getHours();
  if (h < 12) return "Good morning";
  if (h < 18) return "Good afternoon";
  return "Good evening";
}

export default function DashboardPage() {
  const navigate = useNavigate();
  const { data: me } = useGetMeQuery();
  const { data: projects = [] } = useGetProjectsQuery();
  const { data: myCards = [] } = useGetMyCardsQuery();

  const firstName = me?.firstName || me?.username || "";
  const myOpen = myCards.filter((c) => !c.completedAt);
  const myOpenPoints = myOpen.reduce((s, c) => s + (c.storyPoints ?? 0), 0);

  // The dashboard is personal: public projects the user isn't a member of stay off it
  // (they're still reachable from the sidebar and the Projects page).
  const myProjects = projects.filter((p) => p.myRole != null);

  // Group assigned tasks by project so multi-project work stays readable.
  const byProject = projects
    .map((p) => ({ project: p, cards: myOpen.filter((c) => c.projectId === p.id) }))
    .filter((g) => g.cards.length > 0);

  const openCard = (c: CardDto) => navigate(c.boardId ? `/boards/${c.boardId}` : `/projects/${c.projectId}`);

  return (
    <Box>
      <Typography variant="h4">
        {greeting()}
        {firstName ? `, ${firstName}` : ""}
      </Typography>
      <Typography variant="body2" color="text.secondary" mb={2}>
        {new Date().toLocaleDateString(undefined, { weekday: "long", month: "long", day: "numeric" })}
      </Typography>

      {/* Stats */}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(3, 1fr)" }, gap: 1.5, mb: 2 }}>
        <Stat label="Projects" value={String(myProjects.length)} />
        <Stat label="Your open items" value={String(myOpen.length)} />
        <Stat label="Your open points" value={String(myOpenPoints)} />
      </Box>

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", lg: "7fr 5fr" }, gap: 2, alignItems: "start" }}>
        {/* Assigned tasks, grouped by project */}
        <Card>
          <CardContent sx={{ py: 1.5, "&:last-child": { pb: 1.5 } }}>
            <Typography variant="h6" gutterBottom>
              Your Assigned Tasks
            </Typography>
            {myOpen.length === 0 ? (
              <Typography variant="body2" color="text.secondary">
                Nothing is assigned to you right now.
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
                        <Chip
                          size="small"
                          color={cardTypeColor(c.type)}
                          label={cardTypeLabel(c.type)}
                          sx={{ mr: 1, minWidth: 64 }}
                        />
                        <Typography variant="caption" color="text.secondary" sx={{ mr: 1, whiteSpace: "nowrap" }}>
                          {cardRef(c)}
                        </Typography>
                        <ListItemText
                          primary={c.title}
                          primaryTypographyProps={{ variant: "body2", noWrap: true }}
                          secondary={c.epicTitle ?? undefined}
                          secondaryTypographyProps={{ variant: "caption", noWrap: true }}
                        />
                        {c.storyPoints != null && (
                          <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} sx={{ ml: 1 }} />
                        )}
                      </ListItemButton>
                    </ListItem>
                  ))}
                </List>
              ))
            )}
          </CardContent>
        </Card>

        {/* Projects overview: vertical, compact */}
        <Card>
          <CardContent sx={{ py: 1.5, "&:last-child": { pb: 1.5 } }}>
            <Typography variant="h6" gutterBottom>
              Your Projects
            </Typography>
            {myProjects.length === 0 ? (
              <Box sx={{ p: 2, textAlign: "center" }}>
                <Typography color="text.secondary" mb={1}>
                  You don't have any projects yet.
                </Typography>
                <Button variant="contained" component={RouterLink} to="/projects">
                  Create your first project
                </Button>
              </Box>
            ) : (
              <Stack spacing={1}>
                {myProjects.map((p) => (
                  <ProjectOverviewRow key={p.id} project={p} />
                ))}
              </Stack>
            )}
          </CardContent>
        </Card>
      </Box>
    </Box>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <Paper variant="outlined" sx={{ px: 2, py: 1 }}>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      <Typography variant="h6">{value}</Typography>
    </Paper>
  );
}

function ProjectOverviewRow({ project }: { project: ProjectDto }) {
  const { data: boards = [] } = useGetBoardsByProjectQuery(project.id);
  const { data: sprints = [] } = useGetSprintsQuery(project.id);
  const activeSprint = sprints.find((s) => s.isActive);
  const board = boards.find((b) => b.sprintId == null) ?? boards[0];

  return (
    <Paper variant="outlined" sx={{ px: 1.5, py: 1 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={0.5}>
        <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0 }}>
          <Chip size="small" variant="outlined" label={project.key} />
          <Typography fontWeight={600} noWrap>
            {project.name}
          </Typography>
          <Chip size="small" label={projectTypeLabel(project.type)} />
        </Stack>
        <Stack direction="row" spacing={0.5}>
          <Button size="small" component={RouterLink} to={`/projects/${project.id}`}>
            Planning
          </Button>
          {board && (
            <Button size="small" startIcon={<ViewKanbanIcon />} component={RouterLink} to={`/boards/${board.id}`}>
              Board
            </Button>
          )}
        </Stack>
      </Stack>
      {activeSprint ? (
        <Box mt={0.5}>
          <ActiveSprintProgress sprint={activeSprint} />
        </Box>
      ) : (
        <Typography variant="caption" color="text.secondary">
          No active sprint
        </Typography>
      )}
    </Paper>
  );
}
