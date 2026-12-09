import { useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Checkbox,
  Chip,
  IconButton,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import { useGetCardLevelsQuery } from "../store/api";
import type { CardDto } from "../types";
import type { Measure } from "../reports";
import { cardRef, levelPlural } from "../labels";
import { cardColor, readableText } from "../cardColors";
import { epicAmounts, epicProgress, isEpicOverdue, type EpicSortKey } from "../epicBrowse";
import { epicDates } from "../epicDates";
import { ancestorsOf, currentStep, outlineRows, outlineSteps, type OutlineRow } from "../containerOutline";
import { useContainerWork } from "../hooks/useContainerWork";
import { useOutlineOpen } from "../hooks/useOutlineOpen";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";

interface Props {
  projectId: number;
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
  /** The page's sortable header cell. */
  sortHeader: (field: EpicSortKey, label: string, align?: "left" | "right") => ReactNode;
  onOpenCard: (card: CardDto) => void;
  /** A phone: an indented list of title and progress, with no other columns (decision S6). */
  compact: boolean;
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
  row.kind === "loading" ? `loading-${row.parentId}` : `${row.kind}-${row.card.id}`;

/**
 * The Containers page's outline (Specs/SprintAndContainerPages.md section 3): every container
 * nested in the one that holds it, opening to its containers and then its own work.
 *
 * - A chevron opens or closes a row, and the depth control opens or closes a whole level.
 * - Open rows are remembered per project. A first visit shows the top rows closed.
 * - It is a tree grid: Up and Down move between rows, Right opens a row or steps into it, Left
 *   closes it or steps out to its parent, and Enter opens the card.
 * - Work is fetched when its container first opens (`useContainerWork`).
 *
 * Rows the filters leave out stay on screen, muted, while something inside them matches.
 */
export default function ContainerOutline({
  projectId,
  containers,
  sorted,
  matched,
  reveal,
  measure,
  typeNameOf,
  sortHeader,
  onOpenCard,
  compact,
  selection,
}: Props) {
  const { t } = useTranslation();
  const { data: levels = [] } = useGetCardLevelsQuery();
  const { open, setOpen, toggle } = useOutlineOpen(projectId);

  // The path to every match opens while a filter narrows, without being remembered. A row closed
  // by hand stays closed until the filters change.
  const [unrevealed, setUnrevealed] = useState<ReadonlySet<number>>(new Set());
  // The matches as text: the set itself is built anew on every render of the page.
  useAdjustOnChange([reveal, [...matched].join(",")], () => setUnrevealed(new Set()));
  const revealed = reveal ? new Set([...ancestorsOf(matched, containers)].filter((id) => !unrevealed.has(id))) : undefined;

  const steps = outlineSteps(containers);
  const step = currentStep(steps, open);
  const everything = steps.length > 0 && step === steps[steps.length - 1];

  // The containers whose work is on screen: a first pass notes the ones the rows would ask for.
  const base = { containers, sorted, matched, open, reveal: revealed };
  const wanted: number[] = [];
  outlineRows({ ...base, workOf: (id) => (wanted.push(id), []) });
  const workOf = useContainerWork(projectId, wanted, everything);
  const rows = outlineRows({ ...base, workOf });

  const setRowOpen = (id: number, to: boolean) => {
    toggle(id, to);
    if (to && unrevealed.has(id)) setUnrevealed(new Set([...unrevealed].filter((x) => x !== id)));
    if (!to && revealed?.has(id)) setUnrevealed(new Set([...unrevealed, id]));
  };

  const stepLabel = (rank: number, first: boolean) => {
    const level = levels.find((l) => l.rank === rank);
    const name = level ? levelPlural(level) : String(rank);
    return first ? name : t("epics.outline.depthMore", { level: name });
  };

  // One row takes Tab; the arrows move between the rest (a tree grid's roving focus).
  const body = useRef<HTMLTableSectionElement>(null);
  const [focused, setFocused] = useState<string | null>(null);
  const tabStop = rows.some((r) => keyOf(r) === focused) ? focused : rows.length > 0 ? keyOf(rows[0]) : null;
  const focusAt = (index: number) => body.current?.querySelectorAll<HTMLElement>("[data-outline-row]")[index]?.focus();
  const onKeyDown = (e: KeyboardEvent<HTMLTableRowElement>, index: number) => {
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
        if (row.kind === "container" && row.hasChildren) {
          if (row.open) focusAt(index + 1);
          else setRowOpen(row.card.id, true);
        }
        break;
      case "ArrowLeft":
        if (row.kind === "container" && row.open) setRowOpen(row.card.id, false);
        else if (row.parentId != null) focusAt(rows.findIndex((r) => r.kind === "container" && r.card.id === row.parentId));
        break;
      case "Enter":
        if (row.kind !== "loading") onOpenCard(row.card);
        break;
      default:
        return;
    }
    e.preventDefault();
  };

  const picking = selection && !compact ? selection : undefined;
  const columns = (compact ? 2 : 6) + (picking ? 1 : 0);
  const allPicked = matched.size > 0 && [...matched].every((id) => picking?.picked.has(id));

  return (
    <>
      {steps.length > 0 && (
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            {t("epics.outline.depth")}
          </Typography>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={step?.rank ?? null}
            onChange={(_, rank: number | null) => {
              const chosen = steps.find((s) => s.rank === rank);
              if (chosen) setOpen(chosen.open);
            }}
            aria-label={t("epics.outline.depth")}
          >
            {steps.map((s, i) => (
              <ToggleButton key={s.rank} value={s.rank} sx={{ py: 0.25, textTransform: "none" }}>
                {stepLabel(s.rank, i === 0)}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
        </Stack>
      )}
      <Paper variant="outlined" sx={{ overflowX: "auto" }}>
        {picking?.bar}
        <Table size="small" role="treegrid" aria-label={t("epics.outline.label")}>
          {!compact && (
            <TableHead>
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
                {sortHeader("title", t("epics.sort.title"))}
                <TableCell>{t("epics.containers.type")}</TableCell>
                <TableCell>{t("epics.columns.status")}</TableCell>
                {sortHeader("due", t("epics.columns.dates"))}
                {sortHeader("items", t("epics.columns.items"), "right")}
                {sortHeader("progress", t("epics.columns.progress"))}
              </TableRow>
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
              if (row.kind === "loading") {
                return (
                  <TableRow key={key} {...shared}>
                    <TableCell colSpan={columns} sx={{ pl: indent(row.depth, true), color: "text.secondary" }}>
                      <Typography variant="caption">{t("common.loading")}</Typography>
                    </TableCell>
                  </TableRow>
                );
              }
              const container = row.kind === "container" ? row : null;
              return (
                <TableRow
                  key={key}
                  {...shared}
                  hover
                  aria-expanded={container?.hasChildren ? container.open : undefined}
                  selected={!!container && !!picking?.picked.has(row.card.id)}
                  onClick={() => onOpenCard(row.card)}
                  sx={{ cursor: "pointer", opacity: container?.muted ? 0.55 : 1 }}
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
                  <TableCell sx={{ pl: indent(row.depth, !container?.hasChildren) }}>
                    <Stack direction="row" spacing={1} sx={{ alignItems: "center", minWidth: 0 }}>
                      {container?.hasChildren && (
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
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </Paper>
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
