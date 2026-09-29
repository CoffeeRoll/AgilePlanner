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
import EditIcon from "@mui/icons-material/Edit";
import { apiErrorMessage } from "../apiError";
import { bannerBackground, hasContent } from "../banners";
import {
  useCreateBannerMutation,
  useDeleteBannerMutation,
  useGetBannersQuery,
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
  sortOrder: 0,
};

/**
 * System banners: notices shown to every user beneath the navigation bar (AP-24).
 */
export default function BannerSettings() {
  const { data: banners = [] } = useGetBannersQuery();
  const [createBanner] = useCreateBannerMutation();
  const [updateBanner] = useUpdateBannerMutation();
  const [deleteBanner] = useDeleteBannerMutation();

  const [editing, setEditing] = useState<{ id: number | null; draft: SaveBannerDto } | null>(null);
  const [error, setError] = useState<string | null>(null);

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
          <Stack spacing={1}>
            {banners.map((banner) => (
              <Row
                key={banner.id}
                banner={banner}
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
    sortOrder: banner.sortOrder,
  };
}

function Row({
  banner,
  onEdit,
  onToggleActive,
  onDelete,
}: {
  banner: BannerDto;
  onEdit: () => void;
  onToggleActive: () => void;
  onDelete: () => void;
}) {
  const theme = useTheme();
  const background = bannerBackground(banner.backgroundColor, theme.palette.background.paper);

  return (
    <Box sx={{ border: 1, borderColor: "divider", borderRadius: 1, p: 1 }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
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
          <TextField
            label="Order"
            type="number"
            value={draft.sortOrder}
            onChange={(e) => onChange({ ...draft, sortOrder: Number(e.target.value) || 0 })}
            size="small"
            sx={{ width: 100 }}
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
            Dismissing is permanent for that person and there is no way for them to see this
            notice again. Leave it off for anything they must keep seeing.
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
