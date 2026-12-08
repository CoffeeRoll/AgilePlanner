import { useMemo } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  Box,
  Button,
  Chip,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import CardMenuButton from "./CardMenuButton";
import CardTypeChip from "./CardTypeChip";
import CardMarkers from "./CardMarkers";
import ChecklistBadge from "./ChecklistBadge";
import UserAvatar from "./UserAvatar";
import { cardMenuData } from "./useCardFlagMenu";
import { useIsPhone } from "../hooks/useIsPhone";
import {
  UNASSIGNED,
  filterSortWorkItems,
  groupWorkItems,
  isFiltering,
  workItemFacets,
  type WorkItemFilter,
  type WorkItemGroupKey,
  type WorkItemSortKey,
} from "../workItemBrowse";
import FilterBar from "./FilterBar";

/**
 * A filterable, groupable list of work items - the contents of a sprint or of an epic.
 *
 * One component for both because they are the same list asking the same question ("what's left, and
 * who has it?"). The filter lives in the URL rather than component state, so a narrowed view is
 * linkable: `/sprints/27?state=In+Progress&assignee=alice` is a thing you can paste into chat.
 */
export default function WorkItemBrowser({
  cards,
  groupOptions,
  defaultGroup = "none",
  sprintName,
  epicName,
  emptyMessage,
  onOpenCard,
  onCardContextMenu,
}: {
  cards: CardDto[];
  /** Which group-by axes make sense here - grouping a sprint by sprint would say nothing. */
  groupOptions: { value: WorkItemGroupKey; label: string }[];
  defaultGroup?: WorkItemGroupKey;
  sprintName?: (id: number) => string;
  epicName?: (id: number) => string;
  emptyMessage: string;
  onOpenCard: (card: CardDto) => void;
  /** The card menu's opener. Passed only where the reader can edit, since on a phone it also puts
   * the menu's button on every row. */
  onCardContextMenu?: (e: React.MouseEvent, card: CardDto) => void;
}) {
  const [params, setParams] = useSearchParams();
  const { t } = useTranslation();

  const filter = useMemo<WorkItemFilter>(
    () => ({
      search: params.get("q") ?? "",
      state: params.get("state") ?? "",
      assignee: params.get("assignee") ?? "",
      type: params.get("type") ?? "",
      sort: (params.get("sort") as WorkItemSortKey) ?? "order",
      descending: params.get("dir") === "desc",
    }),
    [params],
  );
  const group = (params.get("group") as WorkItemGroupKey) ?? defaultGroup;

  // Only non-default values reach the URL, so a plain sprint link stays plain.
  const set = (key: string, value: string, isDefault: boolean) => {
    const next = new URLSearchParams(params);
    if (isDefault) next.delete(key);
    else next.set(key, value);
    setParams(next, { replace: true });
  };

  const clear = () => {
    const next = new URLSearchParams(params);
    for (const key of ["q", "state", "assignee", "type"]) next.delete(key);
    setParams(next, { replace: true });
  };

  const facets = useMemo(() => workItemFacets(cards), [cards]);
  const shown = useMemo(() => filterSortWorkItems(cards, filter), [cards, filter]);
  const groups = useMemo(
    () => groupWorkItems(shown, group, { sprintName, epicName }),
    [shown, group, sprintName, epicName],
  );

  const narrowing = isFiltering(filter);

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
      <FilterBar
        active={filter.state !== "" || filter.assignee !== "" || filter.type !== ""}
        sx={{ flexWrap: "wrap", mb: 1.5 }}
        primary={
          <TextField
            size="small"
            placeholder={t("cards.browser.search")}
            value={filter.search}
            onChange={(e) => set("q", e.target.value, e.target.value === "")}
            sx={{ minWidth: 180, flexGrow: 1 }}
          />
        }>
        <TextField
          select
          size="small"
          label={t("cards.browser.state")}
          value={filter.state}
          onChange={(e) => set("state", e.target.value, e.target.value === "")}
          sx={{ minWidth: 130 }}
        >
          <MenuItem value="">{t("cards.browser.anyState")}</MenuItem>
          {facets.states.map((s) => (
            <MenuItem key={s} value={s}>
              {s}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("cards.browser.assignee")}
          value={filter.assignee}
          onChange={(e) => set("assignee", e.target.value, e.target.value === "")}
          sx={{ minWidth: 140 }}
        >
          <MenuItem value="">{t("cards.browser.anyone")}</MenuItem>
          {facets.hasUnassigned && <MenuItem value={UNASSIGNED}>{t("cards.browser.unassigned")}</MenuItem>}
          {facets.assignees.map((a) => (
            <MenuItem key={a} value={a}>
              {a}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("cards.browser.type")}
          value={filter.type}
          onChange={(e) => set("type", e.target.value, e.target.value === "")}
          sx={{ minWidth: 120 }}
        >
          <MenuItem value="">{t("cards.browser.anyType")}</MenuItem>
          {facets.types.map((type) => (
            <MenuItem key={type.id} value={String(type.id)}>
              {type.name}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("cards.browser.group")}
          value={group}
          onChange={(e) => set("group", e.target.value, e.target.value === defaultGroup)}
          sx={{ minWidth: 120 }}
        >
          {groupOptions.map((o) => (
            <MenuItem key={o.value} value={o.value}>
              {o.label}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          select
          size="small"
          label={t("cards.browser.sort")}
          value={filter.sort}
          onChange={(e) => set("sort", e.target.value, e.target.value === "order")}
          sx={{ minWidth: 130 }}
        >
          <MenuItem value="order">{t("cards.browser.sortBy.order")}</MenuItem>
          <MenuItem value="ref">{t("cards.browser.sortBy.ref")}</MenuItem>
          <MenuItem value="title">{t("cards.browser.sortBy.title")}</MenuItem>
          <MenuItem value="state">{t("cards.browser.sortBy.state")}</MenuItem>
          <MenuItem value="points">{t("cards.browser.sortBy.points")}</MenuItem>
          <MenuItem value="assignee">{t("cards.browser.sortBy.assignee")}</MenuItem>
        </TextField>
      </FilterBar>

      {shown.length === 0 ? (
        // "Nothing here" would be a lie: there IS work, just none matching. Say which and offer out.
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography gutterBottom sx={{
            color: "text.secondary"
          }}>
            {t("cards.browser.noneMatch", { count: cards.length })}
          </Typography>
          <Button size="small" onClick={clear}>
            {t("cards.browser.clearFilters")}
          </Button>
        </Paper>
      ) : (
        <>
          {narrowing && (
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block",
                mb: 0.5
              }}>
              {t("cards.browser.showing", { shown: shown.length, total: cards.length })}
            </Typography>
          )}
          {groups.map((g) => (
            <Box key={g.key} sx={{
              mb: g.label ? 1.5 : 0
            }}>
              {g.label && (
                <Typography
                  variant="subtitle2"
                  sx={{
                    color: "text.secondary",
                    mt: 1
                  }}>
                  {g.label} ({g.items.length})
                </Typography>
              )}
              <List dense disablePadding>
                {g.items.map((c) => (
                  <WorkItemRow
                    key={c.id}
                    card={c}
                    onOpen={onOpenCard}
                    onContextMenu={onCardContextMenu}
                  />
                ))}
              </List>
            </Box>
          ))}
        </>
      )}
    </Box>
  );
}

/** One row. Completed items read as struck-through, matching the board. */
function WorkItemRow({
  card: c,
  onOpen,
  onContextMenu,
}: {
  card: CardDto;
  onOpen: (c: CardDto) => void;
  onContextMenu?: (e: React.MouseEvent, c: CardDto) => void;
}) {
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  const done = c.completedAt != null;
  return (
    <ListItem
      disablePadding
      disableGutters
      // Set on a phone only: a secondary action pads the row for itself even when it renders nothing.
      secondaryAction={isPhone && onContextMenu ? <CardMenuButton card={c} onOpen={onContextMenu} /> : undefined}
    >
      <ListItemButton
        onClick={() => onOpen(c)}
        onContextMenu={(e) => onContextMenu?.(e, c)}
        {...cardMenuData(c)}
        sx={{
          borderRadius: 1,
          bgcolor: c.isFlagged ? "board.flagged" : undefined,
          borderLeft: (theme) => (c.isBlocked ? `3px solid ${theme.palette.error.main}` : undefined),
        }}
      >
        <CardTypeChip card={c} sx={{ mr: 1, minWidth: 64 }} />
        <ListItemText
          primary={c.title}
          secondary={cardRef(c)}
          slotProps={{
            primary: {
              variant: "body2",
              noWrap: true,
              sx: done ? { textDecoration: "line-through", color: "text.secondary" } : undefined,
            },
            secondary: { variant: "caption" },
          }}
        />
        <Stack
          direction="row"
          spacing={0.5}
          sx={{
            alignItems: "center",
            ml: 1
          }}>
          <CardMarkers card={c} />
          <ChecklistBadge card={c} />
        </Stack>
        <Chip size="small" variant="outlined" label={c.state} sx={{ ml: 1 }} />
        {c.storyPoints != null && (
          <Chip size="small" variant="outlined" label={t("cards.browser.points", { count: c.storyPoints })} sx={{ ml: 0.5 }} />
        )}
        {c.assignedUserName && (
          <Box sx={{ ml: 1 }}>
            <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />
          </Box>
        )}
      </ListItemButton>
    </ListItem>
  );
}
