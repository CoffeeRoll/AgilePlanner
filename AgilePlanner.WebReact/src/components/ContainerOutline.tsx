import { useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Button,
  Checkbox,
  Chip,
  IconButton,
  LinearProgress,
  Paper,
  Snackbar,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from "@mui/material";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import DriveFileMoveOutlinedIcon from "@mui/icons-material/DriveFileMoveOutlined";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import { useGetCardLevelsQuery } from "../store/api";
import type { CardDto, CardTypeDefinitionDto, ProjectType } from "../types";
import type { Measure } from "../reports";
import { cardRef, levelPlural, seededName } from "../labels";
import { cardColor, readableText } from "../cardColors";
import { epicAmounts, epicProgress, isEpicOverdue, type EpicSortKey } from "../epicBrowse";
import { epicDates } from "../epicDates";
import { ancestorsOf, holderIds, outlineRows, type OutlineRow } from "../containerOutline";
import { useContainerWork } from "../hooks/useContainerWork";
import type { useOutlineOpen } from "../hooks/useOutlineOpen";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useOutlineMoves } from "../hooks/useOutlineMoves";
import { parentTargets } from "../moveTargets";
import MoveToDialog from "./MoveToDialog";
import OutlineAddRow from "./OutlineAddRow";
import { canParent } from "../hierarchy";
import { offeredTypes } from "../quickAdd";

interface Props {
  projectId: number;
  projectType: ProjectType;
  /** Which containers are open: the page's, so that it can open the way to one it creates. */
  openState: ReturnType<typeof useOutlineOpen>;
  /** Every container in the project. */
  containers: CardDto[];
  /** The same, in the page's sort. */
  sorted: CardDto[];
  /** The containers that pass the page's filters. */
  matched: ReadonlySet<number>;
  /** A filter narrows the list, so the path to every match opens. */
  reveal: boolean;
  measure: Measure;
  /** A card's type, as the Type column names it. */
  typeNameOf: (card: CardDto) => string;
  /** The page's sortable header cell, with a control of the outline's before the label. */
  sortHeader: (field: EpicSortKey, label: string, align?: "left" | "right", lead?: { node: ReactNode; pl: number }) => ReactNode;
  onOpenCard: (card: CardDto) => void;
  /** A phone: an indented list of title and progress, with no other columns (decision S6). */
  compact: boolean;
  /** Whether rows can be moved: dragged on a desktop, "Move to..." on a phone. */
  canEdit: boolean;
  /** The project's card types, which say what each container may hold. */
  cardTypes: readonly CardTypeDefinitionDto[];
  /**
   * Picking containers to move together, as in the flat table, for someone who can edit. `bar`
   * is the page's row of what to do with them, drawn above the rows.
   */
  selection?: {
    picked: ReadonlySet<number>;
    toggle: (id: number) => void;
    /** Every container that matches, or none. */
    setAll: (all: boolean) => void;
    bar: ReactNode;
  };
}

const keyOf = (row: OutlineRow) =>
  row.kind === "loading" || row.kind === "add" ? `${row.kind}-${row.parentId}` : `${row.kind}-${row.card.id}`;

/**
 * The Containers page's outline (Specs/SprintAndContainerPages.md section 3): every container
 * nested in the one that holds it, opening to its containers and then its own work.
 *
 * - A chevron opens or closes a row, and the header's button opens or closes them all, as the
 *   planning page's columns do.
 * - Open rows are remembered per project. A first visit shows the top rows closed.
 * - It is a tree grid: Up and Down move between rows, Right opens a row or steps into it, Left
 *   closes it or steps out to its parent, and Enter opens the card.
 * - Work is fetched when its container first opens (`useContainerWork`).
 * - Someone who can edit moves a row into another container by dragging it there, or with "Move
 *   to..." on a phone, which has no dragging (`useOutlineMoves`).
 * - They can open any container, an empty one too, and its last row adds to it (`OutlineAddRow`).
 *
 * Rows the filters leave out stay on screen, muted, while something inside them matches.
 */
export default function ContainerOutline({
  projectId,
  projectType,
  openState,
  containers,
  sorted,
  matched,
  reveal,
  measure,
  typeNameOf,
  sortHeader,
  onOpenCard,
  compact,
  canEdit,
  cardTypes,
  selection,
}: Props) {
  const { t } = useTranslation();
  const { data: levels = [] } = useGetCardLevelsQuery();
  const { open, setOpen, toggle } = openState;

  // The path to every match opens while a filter narrows, without being remembered. A row closed
  // by hand stays closed until the filters change.
  const [unrevealed, setUnrevealed] = useState<ReadonlySet<number>>(new Set());
  // The matches as text: the set itself is built anew on every render of the page.
  useAdjustOnChange([reveal, [...matched].join(",")], () => setUnrevealed(new Set()));
  const revealed = reveal ? new Set([...ancestorsOf(matched, containers)].filter((id) => !unrevealed.has(id))) : undefined;

  // "Expand all" opens every container that holds something. With all of them open, the project's
  // work is fetched in one request rather than one per container.
  const holders = holderIds(containers);
  const allOpen = holders.length > 0 && holders.every((id) => open.has(id));
  const everything = allOpen;

  // The containers whose work is on screen: a first pass notes the ones the rows would ask for.
  const base = { containers, sorted, matched, open, reveal: revealed, adding: canEdit };
  const wanted: number[] = [];
  outlineRows({ ...base, workOf: (id) => (wanted.push(id), []) });
  const workOf = useContainerWork(projectId, wanted, everything);
  const rows = outlineRows({ ...base, workOf });

  const setRowOpen = (id: number, to: boolean) => {
    toggle(id, to);
    if (to && unrevealed.has(id)) setUnrevealed(new Set([...unrevealed].filter((x) => x !== id)));
    if (!to && revealed?.has(id)) setUnrevealed(new Set([...unrevealed, id]));
  };

  // One row takes Tab; the arrows move between the rest (a tree grid's roving focus).
  const body = useRef<HTMLTableSectionElement>(null);
  const [focused, setFocused] = useState<string | null>(null);
  const tabStop = rows.some((r) => keyOf(r) === focused) ? focused : rows.length > 0 ? keyOf(rows[0]) : null;
  const focusAt = (index: number) => body.current?.querySelectorAll<HTMLElement>("[data-outline-row]")[index]?.focus();
  const onKeyDown = (e: KeyboardEvent<HTMLTableRowElement>, index: number) => {
    // Keys typed into a row's own fields, the add row's title above all, are theirs.
    if (e.target !== e.currentTarget) return;
    const row = rows[index];
    switch (e.key) {
      case "ArrowDown":
        focusAt(Math.min(index + 1, rows.length - 1));
        break;
      case "ArrowUp":
        focusAt(Math.max(index - 1, 0));
        break;
      case "Home":
        focusAt(0);
        break;
      case "End":
        focusAt(rows.length - 1);
        break;
      case "ArrowRight":
        if (row.kind === "container" && row.openable) {
          if (row.open) focusAt(index + 1);
          else setRowOpen(row.card.id, true);
        }
        break;
      case "ArrowLeft":
        if (row.kind === "container" && row.open) setRowOpen(row.card.id, false);
        else if (row.parentId != null) focusAt(rows.findIndex((r) => r.kind === "container" && r.card.id === row.parentId));
        break;
      case "Enter":
        if (row.kind === "add") body.current?.querySelectorAll<HTMLElement>("[data-outline-row]")[index]?.querySelector("input")?.focus();
        else if (row.kind !== "loading") onOpenCard(row.card);
        break;
      default:
        return;
    }
    e.preventDefault();
  };

  const moves = useOutlineMoves({ containers, cardTypes, open, setOpen });
  const { dragged, over } = moves;
  const draggable = canEdit && !compact;
  const movable = canEdit && compact;
  // The card a phone is moving with "Move to...".
  const [moving, setMoving] = useState<CardDto | null>(null);
  const levelAt = (rank: number) => levels.find((l) => l.rank === rank);
  // What a container's add row offers: the types it may hold, work included, never a marker.
  const offered = offeredTypes([...cardTypes], projectType).filter((x) => !x.timelineMarker);
  const childTypes = (container: CardDto) => {
    const holder = moves.typeOf(container);
    return holder ? offered.filter((x) => canParent(x, holder, "SameProject")) : [];
  };
  // Rows without a grip line up with the ones that have one.
  const gripWidth = draggable ? 4.5 : 0;

  const picking = selection && !compact ? selection : undefined;
  const columns = (compact ? 2 : 6) + (picking ? 1 : 0) + (movable ? 1 : 0);
  const allPicked = matched.size > 0 && [...matched].every((id) => picking?.picked.has(id));

  return (
    <>
      <Paper variant="outlined" sx={{ overflowX: "auto" }}>
        {picking?.bar}
        <Table size="small" role="treegrid" aria-label={t("epics.outline.label")}>
          {!compact && (
            <TableHead>
              {/* While a row that is in a container is dragged, the header is where it comes out:
                  the same height, so nothing under the pointer moves. */}
              {dragged && moves.mayLeave(dragged) ? (
                <TableRow {...moves.outTarget()}>
                  <TableCell
                    colSpan={columns}
                    sx={{
                      textAlign: "center",
                      color: "text.secondary",
                      bgcolor: over === "out" ? "action.selected" : "action.hover",
                      outline: (theme) => `2px dashed ${over === "out" ? theme.palette.primary.main : theme.palette.divider}`,
                      outlineOffset: -4,
                    }}
                  >
                    {t("epics.outline.takeOut")}
                  </TableCell>
                </TableRow>
              ) : (
                <TableRow>
                  {picking && (
                    <TableCell padding="checkbox">
                      <Checkbox
                        size="small"
                        checked={allPicked}
                        indeterminate={picking.picked.size > 0 && !allPicked}
                        onChange={(e) => picking.setAll(e.target.checked)}
                        slotProps={{ input: { "aria-label": t("epics.selection.all") } }}
                      />
                    </TableCell>
                  )}
                  {sortHeader("title", t("epics.sort.title"), "left", {
                    // Over the chevrons, which sit after the grips.
                    pl: draggable ? 5.5 : 1,
                    node: holders.length > 0 && (
                      <Tooltip title={allOpen ? t("planning.collapseAll") : t("planning.expandAll")}>
                        <IconButton
                          size="small"
                          aria-label={allOpen ? t("planning.collapseAll") : t("planning.expandAll")}
                          onClick={() => setOpen(allOpen ? new Set() : new Set([...open, ...holders]))}
                          sx={{ mr: 1 }}
                        >
                          {allOpen ? <UnfoldLessIcon fontSize="small" /> : <UnfoldMoreIcon fontSize="small" />}
                        </IconButton>
                      </Tooltip>
                    ),
                  })}
                  <TableCell>{t("epics.containers.type")}</TableCell>
                  <TableCell>{t("epics.columns.status")}</TableCell>
                  {sortHeader("due", t("epics.columns.dates"))}
                  {sortHeader("items", t("epics.columns.items"), "right")}
                  {sortHeader("progress", t("epics.columns.progress"))}
                </TableRow>
              )}
            </TableHead>
          )}
          <TableBody ref={body}>
            {rows.map((row, index) => {
              const key = keyOf(row);
              const shared = {
                "data-outline-row": true,
                tabIndex: key === tabStop ? 0 : -1,
                "aria-level": row.depth + 1,
                onFocus: () => setFocused(key),
                onKeyDown: (e: KeyboardEvent<HTMLTableRowElement>) => onKeyDown(e, index),
              };
              if (row.kind === "add") {
                return (
                  <OutlineAddRow
                    key={key}
                    projectId={projectId}
                    container={row.card}
                    types={childTypes(row.card)}
                    columns={columns}
                    indent={indent(row.depth, false) + gripWidth}
                    rowProps={shared}
                  />
                );
              }
              if (row.kind === "loading") {
                return (
                  <TableRow key={key} {...shared}>
                    <TableCell colSpan={columns} sx={{ pl: indent(row.depth, true) + gripWidth, color: "text.secondary" }}>
                      <Typography variant="caption">{t("common.loading")}</Typography>
                    </TableCell>
                  </TableRow>
                );
              }
              const container = row.kind === "container" ? row : null;
              // While a row is dragged, the rows that would refuse it dim; the row itself fades.
              const lifted = dragged?.id === row.card.id;
              const refuses = dragged != null && !lifted && !(container && moves.accepts(row.card));
              return (
                <TableRow
                  key={key}
                  {...shared}
                  {...moves.source(row.card, draggable)}
                  {...(container ? moves.containerTarget(row.card) : {})}
                  hover
                  aria-expanded={container?.openable ? container.open : undefined}
                  selected={!!container && !!picking?.picked.has(row.card.id)}
                  onClick={() => onOpenCard(row.card)}
                  sx={{
                    cursor: "pointer",
                    opacity: lifted ? 0.4 : refuses ? 0.35 : container?.muted ? 0.55 : 1,
                    boxShadow: (theme) => (over === row.card.id ? `inset 0 0 0 2px ${theme.palette.primary.main}` : "none"),
                  }}
                >
                  {picking && (
                    <TableCell padding="checkbox" onClick={(ev) => ev.stopPropagation()}>
                      {/* Containers move together; work moves by drag. */}
                      {container && (
                        <Checkbox
                          size="small"
                          tabIndex={-1}
                          checked={picking.picked.has(row.card.id)}
                          onChange={() => picking.toggle(row.card.id)}
                          slotProps={{ input: { "aria-label": t("epics.selection.one", { title: row.card.title }) } }}
                        />
                      )}
                    </TableCell>
                  )}
                  {/* The grip keeps to the left edge, and the indent comes after it. */}
                  <TableCell sx={{ pl: draggable ? 1 : indent(row.depth, !container?.openable) }}>
                    <Stack direction="row" spacing={1} sx={{ alignItems: "center", minWidth: 0 }}>
                      {draggable && (
                        <>
                          <DragIndicatorIcon fontSize="small" sx={{ color: "text.disabled", cursor: "grab" }} />
                          <Box sx={{ width: (theme) => theme.spacing(indent(row.depth, !container?.openable) - 1), flexShrink: 0 }} />
                        </>
                      )}
                      {container?.openable && (
                        <IconButton
                          size="small"
                          tabIndex={-1}
                          aria-label={t(container.open ? "epics.outline.close" : "epics.outline.open", { title: row.card.title })}
                          onClick={(e) => {
                            e.stopPropagation();
                            setRowOpen(row.card.id, !container.open);
                          }}
                        >
                          {container.open ? <ExpandMoreIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />}
                        </IconButton>
                      )}
                      <Chip
                        size="small"
                        label={cardRef(row.card)}
                        sx={{ bgcolor: cardColor(row.card), color: readableText(cardColor(row.card)) }}
                      />
                      <Typography variant="body2" noWrap={compact} sx={{ fontWeight: container ? 600 : 400, minWidth: 0 }}>
                        {row.card.title}
                      </Typography>
                    </Stack>
                  </TableCell>
                  {!compact && (
                    <>
                      <TableCell sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>{typeNameOf(row.card)}</TableCell>
                      <TableCell>
                        <Chip size="small" variant="outlined" label={row.card.state} />
                      </TableCell>
                      <TableCell sx={{ whiteSpace: "nowrap", color: container && isEpicOverdue(row.card) ? "error.main" : undefined }}>
                        {container && (epicDates(row.card) ?? "-")}
                        {container && isEpicOverdue(row.card) && ` · ${t("epics.overdue")}`}
                      </TableCell>
                      <TableCell align="right">{container ? row.card.itemCount : null}</TableCell>
                    </>
                  )}
                  <TableCell sx={{ minWidth: compact ? 96 : 140 }}>
                    {container ? (
                      <Progress card={row.card} measure={measure} compact={compact} />
                    ) : (
                      measure === "points" &&
                      row.card.storyPoints != null && (
                        <Typography variant="caption" sx={{ color: "text.secondary" }}>
                          {t("epics.outline.points", { count: row.card.storyPoints })}
                        </Typography>
                      )
                    )}
                  </TableCell>
                  {movable && (
                    <TableCell padding="none" align="right" onClick={(ev) => ev.stopPropagation()}>
                      <IconButton size="small" aria-label={t("epics.outline.move", { title: row.card.title })} onClick={() => setMoving(row.card)}>
                        <DriveFileMoveOutlinedIcon fontSize="small" />
                      </IconButton>
                    </TableCell>
                  )}
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </Paper>
      {moving && (
        <MoveToDialog
          card={moving}
          groups={parentTargets(
            moving,
            containers,
            moves.typeOf,
            (rank) => {
              const level = levelAt(rank);
              return level ? levelPlural(level) : "";
            },
            (rank) => {
              const level = levelAt(rank);
              return t("planning.noContainer.label", { level: level ? seededName(level.name, level.nameKey) : "" });
            },
          )}
          onPick={(destination) => {
            if (destination.kind === "parent") moves.move(moving, destination.parentId);
            setMoving(null);
          }}
          onClose={() => setMoving(null)}
        />
      )}
      {/* Keyed by the notice, so a move made while one shows gets its own time on screen. A click
          elsewhere, a drag's above all, leaves it showing: only its time or its own buttons end it. */}
      <Snackbar
        key={moves.notice?.id}
        open={moves.notice != null}
        autoHideDuration={moves.notice?.undo ? 8000 : 4000}
        onClose={(_, reason) => {
          if (reason !== "clickaway") moves.clearNotice();
        }}
        message={moves.notice?.text}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
        action={
          moves.notice?.undo && (
            <Button
              color="inherit"
              size="small"
              onClick={() => {
                moves.notice?.undo?.();
                moves.clearNotice();
              }}
            >
              {t("epics.outline.undo")}
            </Button>
          )
        }
      />
    </>
  );
}

/** A row's left padding: a step per level, and the chevron's width on a row without one. */
const indent = (depth: number, noChevron: boolean) => 1 + depth * 2.5 + (noChevron ? 4.5 : 0);

function Progress({ card, measure, compact }: { card: CardDto; measure: Measure; compact: boolean }) {
  const { t } = useTranslation();
  const { done, total } = epicAmounts(card, measure);
  return (
    <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
      <LinearProgress variant="determinate" value={epicProgress(card, measure) * 100} sx={{ flexGrow: 1, height: 6, borderRadius: 3 }} />
      <Box component="span" sx={{ display: compact ? "none" : undefined }}>
        <Typography variant="caption" sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>
          {t(measure === "tasks" ? "epics.progressTasks" : "epics.progressPoints", { done, total })}
        </Typography>
      </Box>
    </Stack>
  );
}
