import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,

  Button,
  Card,
  CardContent,
  CardHeader,
  Chip,
  Divider,
  IconButton,

  List,
  ListItem,
  ListItemButton,
  ListItemText,
  Snackbar,
  Stack,
  Tooltip,
  Typography,
} from "@mui/material";
import BarChartIcon from "@mui/icons-material/BarChart";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import { useGetCardsBySprintQuery, useGetProjectQuery, useGetSprintsQuery } from "../store/api";
import { canEditProject } from "../permissions";
import { useCloneCard } from "../hooks/useCloneCard";
import { SprintStatus, type CardDto, type SprintDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { completedAmount, sprintTotal } from "../reports";
import ArchivedCardDialog from "../components/ArchivedCardDialog";

export default function ArchivePage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const completed = sprints.filter((s) => s.status === SprintStatus.Completed);

  const { clone: cloneCard, cloning } = useCloneCard(projectId);
  const canClone = canEditProject(project);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [snack, setSnack] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  // Clone = a fresh card in the backlog carrying over the details; the archived original
  // stays untouched so sprint history and reports remain accurate.
  const clone = async (card: CardDto) => {
    setError(null);
    try {
      await cloneCard(card);
      setSnack(`"${card.title}" cloned to the backlog.`);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Clone failed.");
    }
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={2}>
        <Typography variant="h4">Completed sprints</Typography>
        <Button startIcon={<BarChartIcon />} component={RouterLink} to={`/projects/${projectId}/reports`}>
          Reports
        </Button>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {completed.length === 0 ? (
        <Typography color="text.secondary">No completed sprints yet.</Typography>
      ) : (
        <Stack spacing={2}>
          {completed.map((s) => (
            <ArchivedSprint
              key={s.id}
              sprint={s}
              projectId={projectId}
              onView={setSelected}
              onClone={canClone ? clone : undefined}
            />
          ))}
        </Stack>
      )}

      {selected && (
        <ArchivedCardDialog
          key={selected.id}
          card={selected}
          cloning={cloning}
          onClone={canClone ? clone : undefined}
          onClose={() => setSelected(null)}
        />
      )}

      <Snackbar
        open={snack != null}
        autoHideDuration={4000}
        onClose={() => setSnack(null)}
        message={snack}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </Box>
  );
}

interface ArchivedSprintProps {
  sprint: SprintDto;
  projectId: number;
  onView: (card: CardDto) => void;
  onClone?: (card: CardDto) => void;
}

function ArchivedSprint({ sprint, projectId, onView, onClone }: ArchivedSprintProps) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const total = sprintTotal(sprint, cards, "points");
  const done = completedAmount(cards, "points");

  const range =
    sprint.startDate || sprint.endDate
      ? `${sprint.startDate ? new Date(sprint.startDate).toLocaleDateString() : "—"} – ${
          sprint.endDate ? new Date(sprint.endDate).toLocaleDateString() : "—"
        }`
      : "No dates";

  return (
    <Card>
      <CardHeader
        title={sprint.name}
        subheader={range}
        action={
          <Stack direction="row" spacing={1} alignItems="center" sx={{ pt: 1, pr: 1 }}>
            <Chip label={`${done}/${total} pts done`} />
            <Button size="small" component={RouterLink} to={`/projects/${projectId}/reports`}>
              View report
            </Button>
          </Stack>
        }
      />
      <Divider />
      <CardContent>
        {cards.length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            No completed items remained on this sprint.
          </Typography>
        ) : (
          <List dense disablePadding>
            {cards.map((c) => (
              <ListItem
                key={c.id}
                disableGutters
                disablePadding
                secondaryAction={
                  <Stack direction="row" spacing={1} alignItems="center">
                    {c.storyPoints != null && <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} />}
                    {onClone && (
                      <Tooltip title="Clone to backlog">
                        <IconButton edge="end" size="small" onClick={() => onClone(c)}>
                          <ContentCopyIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                  </Stack>
                }
              >
                <ListItemButton onClick={() => onView(c)} sx={{ pr: 14 }}>
                  <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} sx={{ mr: 1 }} />
                  <ListItemText
                    primary={c.title}
                    secondary={[
                      cardRef(c),
                      c.assignedUserName,
                      c.completedAt ? `completed ${new Date(c.completedAt).toLocaleDateString()}` : null,
                    ]
                      .filter(Boolean)
                      .join(" · ")}
                  />
                </ListItemButton>
              </ListItem>
            ))}
          </List>
        )}
      </CardContent>
    </Card>
  );
}
