import { useEffect, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Box, Button, IconButton, MenuItem, Paper, Stack, TextField, Tooltip, Typography } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import {
  useAssignCardParentMutation,
  useCreateCardMutation,
  useGetCardLevelsQuery,
  useReorderCardMutation,
} from "../../store/api";
import type { CardDto, CardTypeDefinitionDto, ProjectType } from "../../types";
import type { CardSort } from "../../cardSort";
import type { Destination } from "../../quickAdd";
import { offeredTypes } from "../../quickAdd";
import { canParent, leavesByLevel, outsideLevel, workUnder } from "../../hierarchy";
import { levelPlural, seededName } from "../../labels";
import BucketShell from "./BucketShell";
import EpicBucket from "./EpicBucket";

export interface LevelColumnProps {
  projectId: number;
  projectType: ProjectType;
  /** The rank of the level the column shows. */
  rank: number;
  /** The column's header: its name, or a control that changes what it shows. */
  title?: ReactNode;
  /** The column's own menu, after its name. */
  menu?: ReactNode;
  /** Every card of the project: a container's contents span the backlog, sprints and done work. */
  projectCards: CardDto[];
  cardTypes: CardTypeDefinitionDto[];
  canEdit: boolean;
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  hideCompleted: boolean;
  sort: CardSort;
  onCardClick: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
  onQuickAdd: (destination: Destination) => void;
  onError: (e: unknown) => void;
}

/**
 * One planning column of containers on a level: a bucket per container, and first a "No {level}"
 * bucket of the containers that could go in one and are in none (Specs/PlanningLayouts.md, The
 * "No {level}" bucket). Dropping a card on a bucket puts it in that container, by the rule the
 * server applies; dropping it on "No {level}" takes it out of its container on this level.
 *
 * A layout can show several of these side by side, one per level, so a feature can be dragged
 * from the Features column into an epic in the Epics column.
 */
export default function LevelColumn({
  projectId, projectType, rank, title, menu, projectCards, cardTypes, canEdit, dragged, setDragged,
  hideCompleted, sort, onCardClick, onCardContextMenu, onQuickAdd, onError,
}: LevelColumnProps) {
  const { t } = useTranslation();
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const [createCard] = useCreateCardMutation();
  const [assignCardParent] = useAssignCardParentMutation();
  const [reorderCard] = useReorderCardMutation();

  const level = hierarchyLevels.find((l) => l.rank === rank);
  const levelName = level ? seededName(level.name, level.nameKey) : String(rank);
  const heading = level ? levelPlural(level) : String(rank);
  const typeOf = (c: CardDto) => cardTypes.find((ct) => ct.type === c.type);
  const typesAtLevel = offeredTypes(cardTypes, projectType).filter((ct) => ct.kind === "Container" && ct.level === rank);
  const containers = projectCards.filter((c) => typeOf(c)?.kind === "Container" && c.levelRank === rank);
  const childrenOf = (id: number) => projectCards.filter((c) => c.parentId === id);
  // A container's row inside a bucket opens to what sits in it.
  const nested = { childrenOf, workOf: (id: number) => workUnder(projectCards, id) };

  // The "No {level}" bucket: containers only, as the backlog column already lists work.
  const [noneOpen, setNoneOpen] = useState(true);
  const outside = outsideLevel(projectCards, typeOf, typesAtLevel, rank);

  // Containers start collapsed so a busy project scans as a summary.
  const [expanded, setExpanded] = useState<Set<number>>(new Set());
  const allExpanded = containers.length > 0 && containers.every((c) => expanded.has(c.id));
  const toggle = (id: number) =>
    setExpanded((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const [title_, setTitle] = useState("");
  const [newType, setNewType] = useState<number | null>(null);
  const creatingType = typesAtLevel.find((ct) => ct.type === newType) ?? typesAtLevel[0];
  const add = () => {
    if (!title_.trim() || !creatingType) return;
    createCard({ projectId, title: title_.trim(), type: creatingType.type })
      .unwrap()
      .then(() => setTitle(""))
      .catch(onError);
  };

  // Whether the card being dragged may go in a container: the one rule (hierarchy.ts).
  const mayJoin = (card: CardDto, container: CardDto) => {
    const child = typeOf(card);
    const parent = typeOf(container);
    return card.id !== container.id && !!child && !!parent && canParent(child, parent, "SameProject");
  };

  // Drop into a container's bucket: put the card in it, or reorder to the end when already inside.
  const dropInto = (container: CardDto) => {
    const card = dragged;
    setDragged(null);
    if (!card || !mayJoin(card, container)) return;
    if ((card.parentId ?? null) === container.id) {
      // Already here: send it to the end of the manual rank - but only when that rank is what is
      // on screen, otherwise the card would jump somewhere the sort hides.
      if (sort !== "default") return;
      const last = childrenOf(container.id).filter((c) => c.id !== card.id).at(-1);
      if (last) reorderCard({ id: card.id, body: { afterCardId: last.id } }).unwrap().catch(onError);
      return;
    }
    assignCardParent({ id: card.id, parentId: container.id }).unwrap().catch(onError);
  };

  // Drop on a card inside a container's bucket: reorder when the drag stays in that bucket,
  // otherwise bubble to the bucket drop (putting it in the container).
  const dropOnCardIn = (containerId: number) => (target: CardDto): boolean => {
    if (!dragged || (dragged.parentId ?? null) !== containerId) return false;
    if (dragged.id !== target.id) {
      reorderCard({ id: dragged.id, body: { beforeCardId: target.id } }).unwrap().catch(onError);
    }
    setDragged(null);
    return true;
  };

  // Drop on the "No {level}" bucket: the card leaves its container on this level. The bucket stays
  // until the cards show it gone, rather than vanishing with the drag and coming back with the card.
  const [leaving, setLeaving] = useState<number | null>(null);
  if (leaving != null && projectCards.find((c) => c.id === leaving)?.parentId == null) setLeaving(null);
  const takeOut = () => {
    const card = dragged;
    setDragged(null);
    if (!card || !leavesByLevel(card, projectCards, rank)) return;
    setLeaving(card.id);
    assignCardParent({ id: card.id, parentId: null })
      .unwrap()
      .catch((e: unknown) => {
        setLeaving(null);
        onError(e);
      });
  };
  const dragLeaves = dragged != null && leavesByLevel(dragged, projectCards, rank);

  // The bucket shows when it holds something, or while a card it can take out is dragged, so that
  // there is somewhere to drop it. An empty one otherwise is only noise above the containers. It
  // comes and goes a moment after the drag does: put in at once, it would shift the dragged row out
  // from under the pointer, and the browser would cancel the drag.
  const [offerTakeOut, setOfferTakeOut] = useState(false);
  useEffect(() => {
    const timer = setTimeout(() => setOfferTakeOut(dragLeaves), 0);
    return () => clearTimeout(timer);
  }, [dragLeaves]);
  const noneShown = outside.length > 0 || offerTakeOut || leaving != null;

  return (
    <Box sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
      <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", flexShrink: 0, mb: 1 }}>
        {title ?? <Typography sx={{ fontWeight: 600 }}>{heading}</Typography>}
        {menu}
        <Tooltip title={allExpanded ? t("planning.collapseAll") : t("planning.expandAll")}>
          <IconButton size="small" onClick={() => setExpanded(allExpanded ? new Set() : new Set(containers.map((c) => c.id)))}>
            {allExpanded ? <UnfoldLessIcon fontSize="small" /> : <UnfoldMoreIcon fontSize="small" />}
          </IconButton>
        </Tooltip>
      </Stack>
      <Box sx={{ overflowY: "auto", minHeight: 0, pr: 0.5 }}>
        <Stack spacing={2}>
          {canEdit && creatingType && (
            <Paper variant="outlined" sx={{ p: 1.5 }}>
              <Stack direction="row" spacing={1}>
                {typesAtLevel.length > 1 && (
                  <TextField
                    select
                    size="small"
                    value={creatingType.type}
                    onChange={(e) => setNewType(Number(e.target.value))}
                    slotProps={{ htmlInput: { "aria-label": t("planning.newContainerType") } }}
                    sx={{ minWidth: 120 }}
                  >
                    {typesAtLevel.map((ct) => (
                      <MenuItem key={ct.type} value={ct.type}>
                        {seededName(ct.name, ct.nameKey)}
                      </MenuItem>
                    ))}
                  </TextField>
                )}
                <TextField
                  size="small"
                  fullWidth
                  placeholder={t("planning.newContainerTitle", { type: seededName(creatingType.name, creatingType.nameKey) })}
                  value={title_}
                  onChange={(e) => setTitle(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === "Enter") add();
                  }}
                />
                <Button variant="contained" startIcon={<AddIcon />} disabled={!title_.trim()} onClick={add}>
                  {t("common.add")}
                </Button>
              </Stack>
            </Paper>
          )}

          {noneShown && (
            <BucketShell
              label={t("planning.noContainer.label", { level: levelName })}
              title={t("planning.noContainer.title", { level: levelName, n: outside.length })}
              cards={outside}
              canEdit={canEdit}
              dragged={dragged}
              setDragged={setDragged}
              onDrop={takeOut}
              refusesDrop={dragged != null && !dragLeaves}
              onCardClick={onCardClick}
              onCardContextMenu={onCardContextMenu}
              hideCompleted={hideCompleted}
              sort={sort}
              collapsible
              collapsed={!noneOpen || outside.length === 0}
              onToggleCollapse={() => setNoneOpen((v) => !v)}
              rowVariant="epic"
              nested={nested}
            />
          )}

          {containers.map((container) => (
            <EpicBucket
              key={container.id}
              epic={container}
              cards={childrenOf(container.id)}
              work={workUnder(projectCards, container.id)}
              nested={nested}
              dragged={dragged}
              setDragged={setDragged}
              refusesDrop={dragged != null && !mayJoin(dragged, container) && (dragged.parentId ?? null) !== container.id}
              onDrop={() => dropInto(container)}
              onDropOnCard={dropOnCardIn(container.id)}
              onCardClick={onCardClick}
              onCardContextMenu={onCardContextMenu}
              canEdit={canEdit}
              hideCompleted={hideCompleted}
              sort={sort}
              collapsed={!expanded.has(container.id)}
              onToggleCollapse={() => toggle(container.id)}
              onEditEpic={() => onCardClick(container)}
              onQuickAdd={() => onQuickAdd({ kind: "epic", epicId: container.id, label: container.title })}
            />
          ))}

          {containers.length === 0 && (
            <Typography variant="body2" sx={{ color: "text.secondary" }}>
              {canEdit ? t("planning.noContainersCanEdit", { level: heading }) : t("planning.noContainers", { level: heading })}
            </Typography>
          )}
        </Stack>
      </Box>
    </Box>
  );
}
