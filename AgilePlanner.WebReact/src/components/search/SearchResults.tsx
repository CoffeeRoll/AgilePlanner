import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Button,
  Card,
  CardActionArea,
  Chip,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TableSortLabel,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowDownwardIcon from "@mui/icons-material/ArrowDownward";
import ArrowUpwardIcon from "@mui/icons-material/ArrowUpward";
import type { CardDto, SearchFieldDto } from "../../types";
import { cardRef } from "../../labels";
import CardTypeChip from "../CardTypeChip";
import UserAvatar from "../UserAvatar";
import PriorityIcon from "../PriorityIcon";
import { priorityLabel } from "../../priorities";
import { fmtCalendarDay } from "../timeline/dates";
import { formatDate } from "../../format";
import { formatMinutes } from "../../time";
import {
  availableColumns,
  cardDetailColumns,
  columnLabel,
  columnsFor,
  pluginValue,
  readSearchColumnKeys,
  resetSearchColumns,
  sortChoices,
  writeSearchColumns,
  type SearchColumn,
} from "../../searchColumns";
import { valueLabel } from "../../searchLabels";
import { useIsPhone } from "../../hooks/useIsPhone";
import SearchColumnsMenu from "./SearchColumnsMenu";

interface Props {
  results: CardDto[];
  /** Every match, before paging. */
  total: number;
  /** The fields served, for the plugin fields' columns. */
  fields: SearchFieldDto[];
  loading: boolean;
  /** The search was refused, so there is no count and no "no matches" to show. */
  refused?: boolean;
  /** The sort the results are in, for the header arrows. */
  sort: { field: string; desc: boolean };
  /** Whether this search can sort by a column's field. */
  canSort: (column: SearchColumn) => boolean;
  onSort: (column: SearchColumn) => void;
  onOpen: (card: CardDto) => void;
  onShowMore: () => void;
  /** Beside the Columns menu: the Export button. */
  actions?: ReactNode;
}

/**
 * The results of either search, basic or advanced: the count, the columns this reader chose, and
 * one page at a time with "Show more" (Specs/AdvancedSearch.md D8). A phone gets them as cards
 * rather than as the table (Specs/MobileLayout.md D3).
 */
export default function SearchResults({
  results,
  total,
  fields,
  loading,
  refused,
  sort,
  canSort,
  onSort,
  onOpen,
  onShowMore,
  actions,
}: Props) {
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  // The keys, not the columns: a plugin field's column exists only once the fields have loaded.
  const [keys, setKeys] = useState<string[]>(readSearchColumnKeys);
  const columns = columnsFor(keys, fields);
  const tableWidth = columns.reduce((sum, c) => sum + c.width, 0);

  return (
    <>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", justifyContent: "space-between", mb: 1, flexWrap: "wrap" }}>
        <Typography variant="body2" role="status" aria-live="polite" sx={{ color: "text.secondary" }}>
          {loading ? t("search.searching") : refused ? "" : t("search.results", { count: total })}
        </Typography>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
          <SearchColumnsMenu
            available={availableColumns(fields)}
            keys={keys}
            onChange={(next) => {
              writeSearchColumns(next);
              setKeys(next);
            }}
            onReset={() => {
              resetSearchColumns();
              setKeys(readSearchColumnKeys());
            }}
          />
          {actions}
        </Stack>
      </Stack>

      {isPhone ? (
        <ResultCards
          results={results}
          columns={columns}
          available={availableColumns(fields)}
          loading={loading}
          refused={refused}
          sort={sort}
          canSort={canSort}
          onSort={onSort}
          onOpen={onOpen}
        />
      ) : (
        <Paper variant="outlined" sx={{ overflowX: "auto" }}>
          {/* Fixed layout and explicit widths: columns stay put as the data changes. */}
          <Table size="small" sx={{ tableLayout: "fixed", minWidth: tableWidth }}>
            <TableHead>
              <TableRow>
                {columns.map((column) => {
                  const active = sort.field === column.sort;
                  const direction = active && sort.desc ? "desc" : "asc";
                  return (
                    <TableCell key={column.key} width={column.width} sortDirection={active ? direction : false} sx={{ whiteSpace: "nowrap" }}>
                      {canSort(column) ? (
                        <TableSortLabel
                          active={active}
                          direction={direction}
                          disabled={refused}
                          onClick={() => onSort(column)}
                          // A dimmed arrow on every sortable header, so the affordance is visible
                          // before anyone happens to hover.
                          sx={{ "& .MuiTableSortLabel-icon": { opacity: active ? 1 : 0.35 } }}
                        >
                          {columnLabel(column)}
                        </TableSortLabel>
                      ) : (
                        columnLabel(column)
                      )}
                    </TableCell>
                  );
                })}
              </TableRow>
            </TableHead>
            <TableBody>
              {results.map((card) => (
                <TableRow key={card.id} hover sx={{ cursor: "pointer" }} onClick={() => onOpen(card)}>
                  {columns.map((column) => (
                    <TableCell key={column.key} sx={cellStyle(column.key)}>
                      {column.field ? pluginCell(column.field, card) : cell(column.key, card)}
                    </TableCell>
                  ))}
                </TableRow>
              ))}
              {results.length === 0 && !loading && !refused && (
                <TableRow>
                  <TableCell colSpan={columns.length}>
                    <Typography variant="body2" sx={{ color: "text.secondary", py: 2, textAlign: "center" }}>
                      {t("search.none")}
                    </Typography>
                  </TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </Paper>
      )}

      {results.length < total && (
        <Box sx={{ textAlign: "center", mt: 2 }}>
          {/* The next page from where the loaded rows end, not one bigger page. */}
          <Button onClick={onShowMore} disabled={loading}>
            {loading ? t("common.loading") : t("search.showMore", { shown: results.length, total })}
          </Button>
        </Box>
      )}
    </>
  );
}

/**
 * The results on a phone, as cards (Specs/MobileLayout.md D3): a table of fixed widths never fits
 * one. Each card opens with the ref, the type and the title, then lists the reader's other columns
 * that hold a value, so the Columns menu still decides what a result shows. With no headers to
 * tap, a picker and a direction button sort, the way a header click does.
 */
function ResultCards({
  results,
  columns,
  available,
  loading,
  refused,
  sort,
  canSort,
  onSort,
  onOpen,
}: Pick<Props, "results" | "loading" | "refused" | "sort" | "canSort" | "onSort" | "onOpen"> & {
  columns: SearchColumn[];
  available: SearchColumn[];
}) {
  const { t } = useTranslation();
  const choices = sortChoices(columns, available, sort.field, canSort);
  const active = choices.find((c) => c.sort === sort.field);
  const details = cardDetailColumns(columns);
  const showsType = columns.some((c) => c.key === "type");
  const direction = sort.desc ? t("search.sort.descending") : t("search.sort.ascending");

  return (
    <>
      {choices.length > 0 && !refused && (
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
          <TextField
            select
            size="small"
            fullWidth
            label={t("search.sort.label")}
            value={active?.key ?? ""}
            onChange={(e) => {
              const next = choices.find((c) => c.key === e.target.value);
              if (next) onSort(next);
            }}
          >
            {choices.map((column) => (
              <MenuItem key={column.key} value={column.key}>
                {columnLabel(column)}
              </MenuItem>
            ))}
          </TextField>
          {active && (
            // Choosing the sorted column again flips it, as a second click on its header does.
            <Tooltip title={direction}>
              <IconButton aria-label={direction} onClick={() => onSort(active)}>
                {sort.desc ? <ArrowDownwardIcon /> : <ArrowUpwardIcon />}
              </IconButton>
            </Tooltip>
          )}
        </Stack>
      )}

      <Stack spacing={1}>
        {results.map((card) => (
          <Card key={card.id} variant="outlined">
            <CardActionArea onClick={() => onOpen(card)} sx={{ p: 1.5 }}>
              <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 0.5 }}>
                <Typography variant="body2" sx={{ color: "text.secondary" }}>
                  {cardRef(card)}
                </Typography>
                {showsType && <CardTypeChip card={card} />}
              </Stack>
              <Stack direction="row" spacing={0.75} useFlexGap sx={{ alignItems: "center", flexWrap: "wrap" }}>
                <Typography sx={{ fontWeight: 600 }}>{card.title}</Typography>
                {(card.tags ?? []).map((name) => (
                  <Chip key={name} size="small" variant="outlined" label={name} sx={{ height: 18, fontSize: 11 }} />
                ))}
              </Stack>
              <Stack direction="row" useFlexGap sx={{ flexWrap: "wrap", columnGap: 2, rowGap: 0.5, mt: 0.75 }}>
                {details.map((column) => {
                  const value = column.field ? pluginCell(column.field, card) : cell(column.key, card);
                  // An empty value would only be a dash under a label: the card leaves it out. The
                  // dash is the caption above, or the plain one a missing date formats as.
                  if (value === null || value === empty || value === "-") return null;
                  return (
                    <Box key={column.key} sx={{ minWidth: 0 }}>
                      <Typography variant="caption" sx={{ color: "text.secondary", display: "block" }}>
                        {columnLabel(column)}
                      </Typography>
                      <Box sx={{ typography: "body2" }}>{value}</Box>
                    </Box>
                  );
                })}
              </Stack>
            </CardActionArea>
          </Card>
        ))}
      </Stack>

      {results.length === 0 && !loading && !refused && (
        <Paper variant="outlined">
          <Typography variant="body2" sx={{ color: "text.secondary", py: 2, textAlign: "center" }}>
            {t("search.none")}
          </Typography>
        </Paper>
      )}
    </>
  );
}

/** Cells that hold one short value stay on one line; the title wraps with its tags. */
const cellStyle = (key: string) =>
  key === "title" || key === "type" || key === "assignee"
    ? undefined
    : { whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" };

const empty = (
  <Typography variant="caption" sx={{ color: "text.secondary" }}>
    -
  </Typography>
);

const orEmpty = (value: ReactNode) => (value === null || value === undefined || value === "" ? empty : value);

const ISO_DAY = /^\d{4}-\d{2}-\d{2}$/;

/** A plugin field's value: an option by its label, an ISO day as a date, anything else as stored. */
function pluginCell(field: SearchFieldDto, card: CardDto): ReactNode {
  const text = pluginValue(field, card);
  if (text === null) return empty;
  if (field.kind === "select") return valueLabel(field, text);
  if (field.kind === "calendarDate" && ISO_DAY.test(text)) return fmtCalendarDay(text);
  return text;
}

function cell(key: string, card: CardDto): ReactNode {
  switch (key) {
    case "ref":
      return cardRef(card);
    case "type":
      return <CardTypeChip card={card} />;
    case "title":
      return (
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ alignItems: "center", flexWrap: "wrap" }}>
          <Typography variant="body2">{card.title}</Typography>
          {(card.tags ?? []).map((name) => (
            <Chip key={name} size="small" variant="outlined" label={name} sx={{ height: 18, fontSize: 11 }} />
          ))}
        </Stack>
      );
    case "state":
      return card.state;
    case "priority":
      return card.priority != null ? (
        <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
          <PriorityIcon value={card.priority} />
          <Typography variant="body2">{priorityLabel(card.priority)}</Typography>
        </Stack>
      ) : (
        empty
      );
    case "assignee":
      return card.assignedUserName ? (
        <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", minWidth: 0 }}>
          <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} tooltip={false} />
          <Typography variant="body2" noWrap>
            {card.assignedUserName}
          </Typography>
        </Stack>
      ) : (
        empty
      );
    case "creator":
      return orEmpty(card.createdByName);
    case "points":
      return orEmpty(card.storyPoints);
    case "estimate":
      return orEmpty(formatMinutes(card.allocatedMinutes));
    case "spent":
      return orEmpty(formatMinutes(card.spentMinutes));
    case "epic":
      return orEmpty(card.epicTitle);
    case "start":
      return orEmpty(fmtCalendarDay(card.startDate));
    case "due":
      return orEmpty(fmtCalendarDay(card.dueDate));
    case "created":
      return formatDate(card.createdAt, "monthDayYear");
    case "updated":
      return formatDate(card.updatedAt, "monthDayYear");
    case "completed":
      return card.completedAt ? formatDate(card.completedAt, "monthDayYear") : empty;
    default:
      return null;
  }
}
