import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Autocomplete,
  Box,
  Button,
  IconButton,
  MenuItem,
  Paper,
  Select,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import ErrorOutlineIcon from "@mui/icons-material/ErrorOutlined";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import type { CardLinkDto, DependencyCardDto } from "../../types";
import type { LinkLook } from "../../dependencies/plan";
import { problemKindLabel, type RelationOption } from "../../dependencies/describe";
import { useIsPhone } from "../../hooks/useIsPhone";

interface Props {
  links: readonly CardLinkDto[];
  looks: ReadonlyMap<number, LinkLook>;
  cards: ReadonlyMap<number, DependencyCardDto>;
  /** Cards a new link can be made between: the graph's and the list's. */
  candidates: readonly DependencyCardDto[];
  options: readonly RelationOption[];
  canEdit: boolean;
  slotOf: (card: DependencyCardDto) => string;
  onChange: (linkId: number, optionKey: string) => void;
  onRemove: (linkId: number) => void;
  onAdd: (fromId: number, toId: number, optionKey: string) => void;
}

const ORDER = { loop: 0, error: 1, warning: 2, fine: 3, done: 4, noOrder: 5 } as const;

/**
 * The same links as the graph, as a table (Specs/DependencyGraph.md, "Table view"): the keyboard
 * and screen reader path to everything the graph does, and the default on a phone. On a phone
 * each link is a card rather than a row of seven columns (Specs/MobileLayout.md D3).
 */
export default function LinkTable({ links, looks, cards, candidates, options, canEdit, slotOf, onChange, onRemove, onAdd }: Props) {
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  const [from, setFrom] = useState<DependencyCardDto | null>(null);
  const [to, setTo] = useState<DependencyCardDto | null>(null);
  // Link types may still be loading when the table mounts: until one is picked, the first counts.
  const [picked, setPicked] = useState("");
  const relation = picked || options[0]?.key || "";

  const rows = useMemo(
    () =>
      [...links].sort(
        (a, b) =>
          ORDER[looks.get(a.id)?.status ?? "fine"] - ORDER[looks.get(b.id)?.status ?? "fine"] ||
          a.targetRef.localeCompare(b.targetRef, undefined, { numeric: true }),
      ),
    [links, looks],
  );

  const checkLabel = (look: LinkLook | undefined) => {
    if (!look) return "";
    if (look.problem) return problemKindLabel(look.problem.kind);
    if (look.status === "done") return t("dependencies.table.done");
    if (look.status === "noOrder") return t("dependencies.table.noOrder");
    return t("dependencies.table.fine");
  };

  const cardLabel = (c: DependencyCardDto) => `${c.ref} ${c.title}`;
  const slot = (id: number) => {
    const card = cards.get(id);
    return card ? slotOf(card) : "";
  };

  const relationOf = (link: CardLinkDto, sx: { fontSize?: number; minWidth?: number }) =>
    canEdit ? (
      <Select
        size="small"
        fullWidth={isPhone}
        value={`${link.linkTypeId}:out`}
        onChange={(e) => onChange(link.id, String(e.target.value))}
        inputProps={{ "aria-label": t("dependencies.link.type") }}
        sx={sx}
      >
        {options.map((option) => (
          <MenuItem key={option.key} value={option.key}>
            {option.label}
          </MenuItem>
        ))}
      </Select>
    ) : (
      options.find((o) => o.key === `${link.linkTypeId}:out`)?.label
    );

  const removeButton = (link: CardLinkDto, size?: "small") =>
    canEdit && (
      <IconButton
        size={size}
        aria-label={t("dependencies.table.remove", { source: link.sourceRef, target: link.targetRef })}
        onClick={() => onRemove(link.id)}
      >
        <DeleteOutlineIcon fontSize="small" />
      </IconButton>
    );

  const checkIcon = (look: LinkLook | undefined) => (
    <>
      {look?.problem?.severity === "error" && <ErrorOutlineIcon fontSize="small" color="error" />}
      {look?.problem?.severity === "warning" && <WarningAmberIcon fontSize="small" color="warning" />}
    </>
  );

  return (
    <Box sx={{ overflowX: "auto" }}>
      {isPhone ? (
        <Stack spacing={1}>
          {rows.length === 0 && (
            <Typography variant="body2" sx={{ color: "text.secondary" }}>
              {t("dependencies.table.empty")}
            </Typography>
          )}
          {rows.map((link) => {
            const look = looks.get(link.id);
            return (
              <Paper key={link.id} variant="outlined" data-link-id={link.id} sx={{ p: 1.5 }}>
                <Stack spacing={1}>
                  <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
                    {checkIcon(look)}
                    {/* The table's dash for a link with no order would stand alone here. */}
                    <Typography variant="body2" sx={{ flexGrow: 1 }}>
                      {look?.status === "noOrder" ? "" : checkLabel(look)}
                    </Typography>
                    {removeButton(link)}
                  </Stack>
                  <LinkEnd label={t("dependencies.table.from")} cardRef={link.sourceRef} title={link.sourceTitle} slot={slot(link.sourceCardId)} />
                  <Box sx={{ typography: "body2" }}>{relationOf(link, {})}</Box>
                  <LinkEnd label={t("dependencies.table.to")} cardRef={link.targetRef} title={link.targetTitle} slot={slot(link.targetCardId)} />
                </Stack>
              </Paper>
            );
          })}
        </Stack>
      ) : (
        <Table size="small" aria-label={t("dependencies.view.table")}>
          <TableHead>
            <TableRow>
              <TableCell>{t("dependencies.table.check")}</TableCell>
              <TableCell>{t("dependencies.table.from")}</TableCell>
              <TableCell>{t("dependencies.table.relation")}</TableCell>
              <TableCell>{t("dependencies.table.to")}</TableCell>
              <TableCell>{t("dependencies.table.fromSlot")}</TableCell>
              <TableCell>{t("dependencies.table.toSlot")}</TableCell>
              <TableCell />
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.length === 0 && (
              <TableRow>
                <TableCell colSpan={7}>
                  <Typography variant="body2" sx={{ color: "text.secondary" }}>
                    {t("dependencies.table.empty")}
                  </Typography>
                </TableCell>
              </TableRow>
            )}
            {rows.map((link) => {
              const look = looks.get(link.id);
              return (
                <TableRow key={link.id} hover data-link-id={link.id}>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>
                    <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
                      {checkIcon(look)}
                      <span>{checkLabel(look)}</span>
                    </Stack>
                  </TableCell>
                  <TableCell>
                    <Box component="span" sx={{ fontWeight: 600, mr: 0.75, whiteSpace: "nowrap" }}>{link.sourceRef}</Box>
                    {link.sourceTitle}
                  </TableCell>
                  <TableCell>{relationOf(link, { fontSize: 13, minWidth: 160 })}</TableCell>
                  <TableCell>
                    <Box component="span" sx={{ fontWeight: 600, mr: 0.75, whiteSpace: "nowrap" }}>{link.targetRef}</Box>
                    {link.targetTitle}
                  </TableCell>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>{slot(link.sourceCardId)}</TableCell>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>{slot(link.targetCardId)}</TableCell>
                  <TableCell padding="checkbox">{removeButton(link, "small")}</TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}
      {canEdit && (
        <Stack direction={{ xs: "column", md: "row" }} spacing={1} sx={{ mt: 2, alignItems: { md: "center" } }}>
          <Autocomplete
            size="small"
            options={candidates as DependencyCardDto[]}
            value={from}
            onChange={(_, value) => setFrom(value)}
            getOptionLabel={cardLabel}
            isOptionEqualToValue={(a, b) => a.id === b.id}
            renderInput={(params) => <TextField {...params} label={t("dependencies.table.addFrom")} />}
            sx={{ flex: 1, minWidth: 220 }}
          />
          <Select
            size="small"
            value={relation}
            onChange={(e) => setPicked(String(e.target.value))}
            inputProps={{ "aria-label": t("dependencies.table.relation") }}
            sx={{ minWidth: 180 }}
          >
            {options.map((option) => (
              <MenuItem key={option.key} value={option.key}>
                {option.label}
              </MenuItem>
            ))}
          </Select>
          <Autocomplete
            size="small"
            options={candidates.filter((c) => c.id !== from?.id) as DependencyCardDto[]}
            value={to}
            onChange={(_, value) => setTo(value)}
            getOptionLabel={cardLabel}
            isOptionEqualToValue={(a, b) => a.id === b.id}
            renderInput={(params) => <TextField {...params} label={t("dependencies.table.addTo")} />}
            sx={{ flex: 1, minWidth: 220 }}
          />
          <Button
            variant="contained"
            disabled={!from || !to || !relation}
            onClick={() => {
              if (!from || !to) return;
              onAdd(from.id, to.id, relation);
              setFrom(null);
              setTo(null);
            }}
          >
            {t("dependencies.table.add")}
          </Button>
        </Stack>
      )}
    </Box>
  );
}

/** One end of a link on a phone's card: the card, and under it the slot it is planned in. */
function LinkEnd({ label, cardRef, title, slot }: { label: string; cardRef: string; title: string; slot: string }) {
  return (
    <Box>
      <Typography variant="caption" sx={{ color: "text.secondary", display: "block" }}>
        {label}
      </Typography>
      <Typography variant="body2">
        <Box component="span" sx={{ fontWeight: 600, mr: 0.75 }}>
          {cardRef}
        </Box>
        {title}
      </Typography>
      {slot && (
        <Typography variant="caption" sx={{ color: "text.secondary" }}>
          {slot}
        </Typography>
      )}
    </Box>
  );
}
