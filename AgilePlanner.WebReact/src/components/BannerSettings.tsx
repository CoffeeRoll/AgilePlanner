import { useState } from "react";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CardHeader,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
  useTheme,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import EditIcon from "@mui/icons-material/Edit";
import { apiErrorMessage } from "../apiError";
import { bannerBackground, hasContent, moveBanner } from "../banners";
import {
  useCreateBannerMutation,
  useDeleteBannerMutation,
  useGetBannersQuery,
  useReorderBannersMutation,
  useUpdateBannerMutation,
} from "../store/api";
import type { BannerDto, BannerSegmentDto, SaveBannerDto } from "../types";
import { BannerSegments } from "./BannerStrip";

const BLANK: SaveBannerDto = {
  segments: [{ text: "", color: null, href: null, bold: false }],
  backgroundColor: null,
  isActive: true,
  // Matches the server default, and for the same reason: a dismissal cannot be undone, so
  // allowing one is a decision an administrator makes rather than the state they fall into.
  isDismissible: false,
};

/**
 * System banners: notices shown to every user beneath the navigation bar (AP-24).
 */
export default function BannerSettings() {
  const { data: banners = [] } = useGetBannersQuery();
  const [createBanner] = useCreateBannerMutation();
  const [updateBanner] = useUpdateBannerMutation();
  const [deleteBanner] = useDeleteBannerMutation();
  const [reorderBanners] = useReorderBannersMutation();

  const [editing, setEditing] = useState<{ id: number | null; draft: SaveBannerDto } | null>(null);
  const [error, setError] = useState<string | null>(null);
  /** The banner being dragged, or null. Matches how the board tracks a dragged card. */
  const [dragged, setDragged] = useState<number | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
      return true;
    } catch (e) {
      // The server's message is the useful one here: it names the offending colour or link.
      setError(apiErrorMessage(e));
      return false;
    }
  };

  const save = async () => {
    if (!editing) return;
    const { id, draft } = editing;
    const ok = await run(() =>
      id === null ? createBanner(draft).unwrap() : updateBanner({ id, body: draft }).unwrap(),
    );
    if (ok) setEditing(null);
  };

  return (
    <Card>
      <CardHeader
        title="Banners"
        subheader="Notices shown to everyone, directly below the navigation bar"
        action={
          <Button startIcon={<AddIcon />} onClick={() => setEditing({ id: null, draft: structuredClone(BLANK) })}>
            New banner
          </Button>
        }
      />
      <CardContent>
        {error && (
          <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
            {error}
          </Alert>
        )}

        {banners.length === 0 ? (
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            No banners yet. Nothing is shown above the app until one is added and switched on.
          </Typography>
        ) : (
          <>
            {banners.length > 1 && (
              <Typography variant="caption" sx={{ color: "text.secondary", display: "block", mb: 1 }}>
                Drag a banner by its handle to change the order they appear in.
              </Typography>
            )}
            <Stack spacing={1}>
              {banners.map((banner) => (
                <Row
                  key={banner.id}
                  banner={banner}
                  isDragged={dragged === banner.id}
                  onDragStart={() => setDragged(banner.id)}
                  onDragEnd={() => setDragged(null)}
                  onDropHere={() => {
                    // Read the order from what is on screen, move one banner, send the result.
                    const ids = banners.map((b) => b.id);
                    const next = moveBanner(ids, dragged ?? -1, banner.id);
                    setDragged(null);
                    if (next !== ids) {
                      void run(() => reorderBanners(next).unwrap());
                    }
                  }}
                  onEdit={() => setEditing({ id: banner.id, draft: toDraft(banner) })}
                  onToggleActive={() =>
                    void run(() =>
                      updateBanner({ id: banner.id, body: { ...toDraft(banner), isActive: !banner.isActive } }).unwrap(),
                    )
                  }
                  onDelete={() => void run(() => deleteBanner(banner.id).unwrap())}
                />
              ))}
            </Stack>
          </>
        )}
      </CardContent>

      {editing && (
        <Editor
          draft={editing.draft}
          isNew={editing.id === null}
          onChange={(draft) => setEditing({ ...editing, draft })}
          onCancel={() => setEditing(null)}
          onSave={() => void save()}
        />
      )}
    </Card>
  );
}

function toDraft(banner: BannerDto): SaveBannerDto {
  return {
    segments: banner.segments.map((s) => ({ ...s })),
    backgroundColor: banner.backgroundColor ?? null,
    isActive: banner.isActive,
    isDismissible: banner.isDismissible,
  };
}

function Row({
  banner,
  isDragged,
  onDragStart,
  onDragEnd,
  onDropHere,
  onEdit,
  onToggleActive,
  onDelete,
}: {
  banner: BannerDto;
  isDragged: boolean;
  onDragStart: () => void;
  onDragEnd: () => void;
  onDropHere: () => void;
  onEdit: () => void;
  onToggleActive: () => void;
  onDelete: () => void;
}) {
  const theme = useTheme();
  const background = bannerBackground(banner.backgroundColor, theme.palette.background.paper);

  return (
    <Box
      // The whole row is a drop target, but only the handle starts a drag. Making the row itself
      // draggable would mean a click that drifts a pixel inside the preview begins a reorder
      // instead of doing nothing, and the switch and buttons live in here too.
      onDragOver={(e) => e.preventDefault()}
      onDrop={(e) => {
        e.preventDefault();
        onDropHere();
      }}
      sx={{
        border: 1,
        borderColor: "divider",
        borderRadius: 1,
        p: 1,
        opacity: isDragged ? 0.4 : 1,
      }}
    >
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
        <Tooltip title="Drag to reorder">
          {/* The span carries the drag, not the icon: MUI's SvgIcon does not take `draggable`. */}
          <Box
            component="span"
            draggable
            onDragStart={onDragStart}
            onDragEnd={onDragEnd}
            aria-label="Drag to reorder"
            sx={{ display: "flex", cursor: "grab", color: "text.secondary" }}
          >
            <DragIndicatorIcon fontSize="small" />
          </Box>
        </Tooltip>
        <Box
          sx={{
            flexGrow: 1,
            minWidth: 0,
            backgroundColor: background,
            color: theme.palette.getContrastText(background),
            px: 1,
            py: 0.5,
            borderRadius: 0.5,
            // Inactive banners are shown faded rather than hidden: "off" has to look different
            // from "deleted", or an administrator cannot tell which one they did.
            opacity: banner.isActive ? 1 : 0.5,
          }}
        >
          <Typography variant="body2" component="div">
            <BannerSegments
              segments={banner.segments}
              fallbackColor={theme.palette.getContrastText(background)}
            />
          </Typography>
        </Box>

        {banner.isDismissible && (
          <Tooltip title="Readers may permanently hide this for themselves">
            <Chip size="small" variant="outlined" label="Dismissible" />
          </Tooltip>
        )}

        <Tooltip title={banner.isActive ? "Shown to everyone" : "Hidden, but kept"}>
          <Switch size="small" checked={banner.isActive} onChange={onToggleActive} />
        </Tooltip>

        <IconButton size="small" aria-label="Edit banner" onClick={onEdit}>
          <EditIcon fontSize="small" />
        </IconButton>
        <IconButton size="small" aria-label="Delete banner" onClick={onDelete}>
          <DeleteOutlineIcon fontSize="small" />
        </IconButton>
      </Stack>
    </Box>
  );
}

function Editor({
  draft,
  isNew,
  onChange,
  onCancel,
  onSave,
}: {
  draft: SaveBannerDto;
  isNew: boolean;
  onChange: (draft: SaveBannerDto) => void;
  onCancel: () => void;
  onSave: () => void;
}) {
  const theme = useTheme();
  const background = bannerBackground(draft.backgroundColor, theme.palette.background.paper);
  const setSegment = (i: number, patch: Partial<BannerSegmentDto>) =>
    onChange({ ...draft, segments: draft.segments.map((s, j) => (j === i ? { ...s, ...patch } : s)) });

  return (
    <Dialog open fullWidth maxWidth="md" onClose={onCancel}>
      <DialogTitle>{isNew ? "New banner" : "Edit banner"}</DialogTitle>
      <DialogContent>
        <Typography variant="caption" sx={{ color: "text.secondary" }}>
          A banner is built from segments, so one notice can mix colours and links. Colours are hex
          values such as #c62828. Links may be http(s) or a path in this app such as /projects.
        </Typography>

        <Box
          sx={{
            my: 2,
            p: 1,
            borderRadius: 1,
            backgroundColor: background,
            color: theme.palette.getContrastText(background),
          }}
        >
          <Typography variant="body2" component="div" sx={{ textAlign: "center" }}>
            {/* The preview uses the same renderer, colours and alignment as the real strip, so
                what is shown here is what users get rather than something close to it. */}
            <BannerSegments
              segments={draft.segments.filter(hasContent)}
              fallbackColor={theme.palette.getContrastText(background)}
            />
          </Typography>
        </Box>

        <Stack spacing={1}>
          {draft.segments.map((segment, i) => (
            <Stack key={i} direction="row" spacing={1} sx={{ alignItems: "center" }}>
              <TextField
                label={`Segment ${i + 1}`}
                value={segment.text}
                onChange={(e) => setSegment(i, { text: e.target.value })}
                size="small"
                sx={{ flexGrow: 1 }}
              />
              <TextField
                label="Colour"
                placeholder="#c62828"
                value={segment.color ?? ""}
                onChange={(e) => setSegment(i, { color: e.target.value || null })}
                size="small"
                sx={{ width: 120 }}
              />
              <TextField
                label="Link"
                placeholder="/projects"
                value={segment.href ?? ""}
                onChange={(e) => setSegment(i, { href: e.target.value || null })}
                size="small"
                sx={{ width: 180 }}
              />
              <FormControlLabel
                control={
                  <Checkbox
                    checked={Boolean(segment.bold)}
                    onChange={(e) => setSegment(i, { bold: e.target.checked })}
                  />
                }
                label="Bold"
              />
              <IconButton
                size="small"
                aria-label={`Remove segment ${i + 1}`}
                disabled={draft.segments.length === 1}
                onClick={() => onChange({ ...draft, segments: draft.segments.filter((_, j) => j !== i) })}
              >
                <DeleteOutlineIcon fontSize="small" />
              </IconButton>
            </Stack>
          ))}
          <Box>
            <Button
              size="small"
              startIcon={<AddIcon />}
              onClick={() =>
                onChange({
                  ...draft,
                  segments: [...draft.segments, { text: "", color: null, href: null, bold: false }],
                })
              }
            >
              Add segment
            </Button>
          </Box>
        </Stack>

        <Stack direction="row" spacing={2} sx={{ mt: 2, alignItems: "center", flexWrap: "wrap" }} useFlexGap>
          <TextField
            label="Background"
            placeholder="#fff4e5"
            helperText="Hex only"
            value={draft.backgroundColor ?? ""}
            onChange={(e) => onChange({ ...draft, backgroundColor: e.target.value || null })}
            size="small"
            sx={{ width: 140 }}
          />
          <FormControlLabel
            control={
              <Switch checked={draft.isActive} onChange={(e) => onChange({ ...draft, isActive: e.target.checked })} />
            }
            label="Shown to everyone"
          />
          <FormControlLabel
            control={
              <Switch
                checked={draft.isDismissible}
                onChange={(e) => onChange({ ...draft, isDismissible: e.target.checked })}
              />
            }
            label="Readers may dismiss"
          />
        </Stack>

        {draft.isDismissible && (
          <Alert severity="info" sx={{ mt: 2 }}>
            Readers can hide this for themselves, and it stays hidden until the banner is edited.
            Leave this off for anything they must keep seeing.
          </Alert>
        )}

        {!isNew && (
          <Alert severity="info" sx={{ mt: 2 }}>
            Saving shows this banner again to everyone who had dismissed it. Reordering the list
            does not.
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onCancel}>Cancel</Button>
        <Button variant="contained" onClick={onSave}>
          Save
        </Button>
      </DialogActions>
    </Dialog>
  );
}
