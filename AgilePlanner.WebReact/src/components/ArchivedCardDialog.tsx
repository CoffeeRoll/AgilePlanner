import {
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  Stack,
  Typography,
} from "@mui/material";
import CloseIcon from "@mui/icons-material/Close";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import { useGetCommentsQuery } from "../store/api";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import CardTypeChip from "./CardTypeChip";
import MarkdownView from "./MarkdownView";
import UserAvatar from "./UserAvatar";
import { formatDate } from "../format";

interface Props {
  card: CardDto;
  cloning: boolean;
  /** Omit to hide the clone action (read-only viewers can't create cards). */
  onClone?: (card: CardDto) => void;
  onClose: () => void;
}

/**
 * Read-only viewer for a card on a completed (archived) sprint. Archived cards are the
 * historical record behind sprint reports, so they aren't editable - re-doing the work
 * happens by cloning the card into the backlog as a fresh item.
 */
export default function ArchivedCardDialog({ card, cloning, onClone, onClose }: Props) {
  const { data: comments = [] } = useGetCommentsQuery(card.id);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <CardTypeChip card={card} />
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {card.title}
          </Typography>
          <IconButton size="small" onClick={onClose}>
            <CloseIcon />
          </IconButton>
        </Stack>
      </DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Stack direction="row" spacing={3} useFlexGap sx={{
            flexWrap: "wrap"
          }}>
            <Meta label="Item" value={cardRef(card)} />
            <Meta label="Points" value={card.storyPoints != null ? String(card.storyPoints) : "-"} />
            <Meta
              label="Completed"
              value={card.completedAt ? formatDate(card.completedAt, "dateTime") : "Not completed"}
            />
            <Box>
              <Typography
                variant="caption"
                sx={{
                  color: "text.secondary",
                  display: "block"
                }}>
                Assignee
              </Typography>
              {card.assignedUserName ? (
                <Stack direction="row" spacing={1} sx={{
                  alignItems: "center"
                }}>
                  <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={20} />
                  <Typography variant="body2">{card.assignedUserName}</Typography>
                </Stack>
              ) : (
                <Typography variant="body2">-</Typography>
              )}
            </Box>
          </Stack>

          <Box>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block"
              }}>
              Description
            </Typography>
            {card.description ? (
              <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>
                {card.description}
              </Typography>
            ) : (
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                <em>No description.</em>
              </Typography>
            )}
          </Box>

          <Divider />
          <Typography variant="subtitle2">Comments</Typography>
          {comments.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              No comments.
            </Typography>
          ) : (
            <Stack spacing={1}>
              {comments.map((c) => (
                <Box key={c.id} sx={{ borderLeft: 3, borderColor: "primary.main", pl: 1 }}>
                  <Typography variant="caption" sx={{
                    color: "text.secondary"
                  }}>
                    <b>{c.authorName}</b> · {formatDate(c.createdAt, "dateTime")}
                  </Typography>
                  <MarkdownView>{c.body}</MarkdownView>
                </Box>
              ))}
            </Stack>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Close</Button>
        {onClone && (
          <Button variant="contained" startIcon={<ContentCopyIcon />} disabled={cloning} onClick={() => onClone(card)}>
            {cloning ? "Cloning…" : "Clone to backlog"}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}

function Meta({ label, value }: { label: string; value: string }) {
  return (
    <Box>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block"
        }}>
        {label}
      </Typography>
      <Typography variant="body2">{value}</Typography>
    </Box>
  );
}
