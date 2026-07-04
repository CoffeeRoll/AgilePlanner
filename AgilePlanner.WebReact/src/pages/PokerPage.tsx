import { useState } from "react";
import { useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import HourglassEmptyIcon from "@mui/icons-material/HourglassEmpty";
import VisibilityIcon from "@mui/icons-material/Visibility";
import RestartAltIcon from "@mui/icons-material/RestartAlt";
import {
  useCastPokerVoteMutation,
  useClearPokerVotesMutation,
  useGetMeQuery,
  useGetPokerStateQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useRevealPokerVotesMutation,
  useUpdateCardMutation,
} from "../store/api";
import { CardType, type CardDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import UserAvatar from "../components/UserAvatar";

const DECK = [0, 1, 2, 3, 5, 8, 13, 21];

/** Planning poker: members vote on story points for unestimated tasks, reveal together,
 * then apply the agreed value. Votes poll every few seconds so the session stays live. */
export default function PokerPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: cards = [] } = useGetProjectCardsQuery(projectId);
  const { data: me } = useGetMeQuery();

  const canVote = canEditProject(project);

  const candidates = cards.filter((c) => c.type !== CardType.Epic && !c.completedAt && c.storyPoints == null);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const selected = candidates.find((c) => c.id === selectedId) ?? candidates[0] ?? null;

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Typography variant="h4" mb={0.5}>
        Planning poker
      </Typography>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Pick a task, everyone votes in secret, reveal together, then apply the agreed estimate.
      </Typography>

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "340px 1fr" }, gap: 2, alignItems: "start" }}>
        {/* Unestimated tasks */}
        <Paper variant="outlined" sx={{ maxHeight: "calc(100vh - 220px)", overflowY: "auto" }}>
          {candidates.length === 0 ? (
            <Typography variant="body2" color="text.secondary" sx={{ p: 2 }}>
              Every open task has an estimate. 🎉
            </Typography>
          ) : (
            <List dense disablePadding>
              {candidates.map((c) => (
                <ListItemButton key={c.id} selected={selected?.id === c.id} onClick={() => setSelectedId(c.id)}>
                  <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} sx={{ mr: 1 }} />
                  <ListItemText
                    primary={c.title}
                    secondary={cardRef(c)}
                    primaryTypographyProps={{ variant: "body2", noWrap: true }}
                  />
                </ListItemButton>
              ))}
            </List>
          )}
        </Paper>

        {/* Voting panel */}
        {selected ? (
          <VotingPanel key={selected.id} card={selected} myUserId={me?.id ?? ""} canVote={canVote} />
        ) : (
          <Paper variant="outlined" sx={{ p: 3 }}>
            <Typography color="text.secondary">Select a task to start estimating.</Typography>
          </Paper>
        )}
      </Box>
    </Box>
  );
}

function VotingPanel({ card, myUserId, canVote }: { card: CardDto; myUserId: string; canVote: boolean }) {
  // Poll so everyone at the table sees votes/reveals arrive without refreshing.
  const { data: state } = useGetPokerStateQuery(card.id, { pollingInterval: 3000 });
  const [castVote] = useCastPokerVoteMutation();
  const [reveal] = useRevealPokerVotesMutation();
  const [clear] = useClearPokerVotesMutation();
  const [updateCard] = useUpdateCardMutation();
  const [error, setError] = useState<string | null>(null);

  const votes = state?.votes ?? [];
  const revealed = state?.revealed ?? false;
  const myVote = votes.find((v) => v.userId === myUserId)?.points ?? null;
  const revealedValues = votes.map((v) => v.points).filter((p): p is number => p != null);
  const average = revealed && revealedValues.length > 0
    ? Math.round((revealedValues.reduce((s, p) => s + p, 0) / revealedValues.length) * 10) / 10
    : null;

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  // Apply the agreed estimate via the full-update contract, carrying every field over.
  const applyPoints = (points: number) =>
    run(() =>
      updateCard({
        id: card.id,
        body: {
          title: card.title,
          description: card.description,
          type: card.type,
          boardId: card.boardId,
          columnId: card.columnId,
          swimlaneId: card.swimlaneId,
          sprintId: card.sprintId,
          epicId: card.epicId,
          color: card.color,
          priority: card.priority,
          startDate: card.startDate,
          dueDate: card.dueDate,
          sortOrder: card.sortOrder,
          storyPoints: points,
          assignedUserId: card.assignedUserId,
        },
      }).unwrap(),
    );

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" mb={1}>
        <Chip size="small" color={cardTypeColor(card.type)} label={cardTypeLabel(card.type)} />
        <Typography variant="caption" color="text.secondary">
          {cardRef(card)}
        </Typography>
        <Typography variant="h6" sx={{ overflowWrap: "anywhere" }}>
          {card.title}
        </Typography>
      </Stack>
      {card.description && (
        <Typography variant="body2" color="text.secondary" mb={2} sx={{ whiteSpace: "pre-wrap" }}>
          {card.description}
        </Typography>
      )}

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Deck */}
      {canVote && (
        <>
          <Typography variant="subtitle2" gutterBottom>
            Your vote
          </Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap mb={2}>
            {DECK.map((points) => (
              <Button
                key={points}
                variant={myVote === points ? "contained" : "outlined"}
                onClick={() => run(() => castVote({ cardId: card.id, points }).unwrap())}
                sx={{ minWidth: 52, fontSize: "1.1rem", fontWeight: 700 }}
              >
                {points}
              </Button>
            ))}
          </Stack>
        </>
      )}

      {/* Voters */}
      <Typography variant="subtitle2" gutterBottom>
        Votes ({votes.length})
      </Typography>
      {votes.length === 0 ? (
        <Typography variant="body2" color="text.secondary" mb={2}>
          No votes yet.
        </Typography>
      ) : (
        <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap mb={2}>
          {votes.map((v) => (
            <Stack key={v.userId} alignItems="center" spacing={0.5} sx={{ width: 64 }}>
              <UserAvatar name={v.displayName} imageUrl={v.profileImageUrl} size={36} />
              {v.points != null ? (
                <Chip size="small" color="primary" label={v.points} />
              ) : (
                <HourglassEmptyIcon fontSize="small" color="disabled" titleAccess="Voted (hidden)" />
              )}
              <Typography variant="caption" noWrap sx={{ maxWidth: 64 }}>
                {v.displayName.split(" ")[0]}
              </Typography>
            </Stack>
          ))}
        </Stack>
      )}

      {/* Actions */}
      {canVote && (
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {!revealed && votes.length > 0 && (
            <Button variant="contained" startIcon={<VisibilityIcon />} onClick={() => run(() => reveal(card.id).unwrap())}>
              Reveal votes
            </Button>
          )}
          {revealed && average != null && (
            <Button
              variant="contained"
              color="success"
              startIcon={<CheckCircleIcon />}
              onClick={() => applyPoints(Math.round(average))}
            >
              Apply {Math.round(average)} pts (avg {average})
            </Button>
          )}
          {votes.length > 0 && (
            <Button startIcon={<RestartAltIcon />} onClick={() => run(() => clear(card.id).unwrap())}>
              New round
            </Button>
          )}
        </Stack>
      )}
    </Paper>
  );
}
