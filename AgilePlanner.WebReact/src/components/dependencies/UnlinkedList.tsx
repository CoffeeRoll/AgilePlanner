import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Checkbox,
  FormControlLabel,
  IconButton,
  List,
  ListItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import AddCircleOutlineIcon from "@mui/icons-material/AddCircleOutlined";
import LinkIcon from "@mui/icons-material/Link";
import { useSearchCardsQuery } from "../../store/api";
import { useDebounced } from "../../hooks/useDebounced";
import type { DependencyCardDto } from "../../types";
import { CARD_DRAG_TYPE, fromCardDto } from "./cardRows";

interface Props {
  projectId: number;
  /** The scope's cards without links, less any already dropped onto the graph. */
  cards: readonly DependencyCardDto[];
  /** Ids already on the graph, which a search leaves out. */
  onGraph: ReadonlySet<number>;
  canLink: boolean;
  slotOf: (card: DependencyCardDto) => string;
  onAdd: (card: DependencyCardDto) => void;
  onLinkTo: (card: DependencyCardDto) => void;
}

/**
 * The side list (Specs/DependencyGraph.md, "The side list"): the scope's cards with no links, which
 * can be searched, dragged onto the graph, or added and linked without dragging. "Whole project"
 * turns the search into the project's typeahead, for a card outside the scope.
 */
export default function UnlinkedList({ projectId, cards, onGraph, canLink, slotOf, onAdd, onLinkTo }: Props) {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [wholeProject, setWholeProject] = useState(false);
  const [allProjects, setAllProjects] = useState(false);
  const term = useDebounced(search.trim());

  const { data: found = [] } = useSearchCardsQuery(
    { projectId: allProjects ? undefined : projectId, search: term, limit: 30 },
    { skip: !wholeProject || term.length < 2 },
  );

  const rows = useMemo(() => {
    if (wholeProject) {
      return found.filter((c) => !onGraph.has(c.id)).map((c) => fromCardDto(c, false));
    }
    const needle = term.toLowerCase();
    return needle
      ? cards.filter((c) => c.ref.toLowerCase().includes(needle) || c.title.toLowerCase().includes(needle))
      : [...cards];
  }, [wholeProject, found, onGraph, cards, term]);

  return (
    <Stack spacing={1} sx={{ height: "100%", minHeight: 0 }}>
      <TextField
        size="small"
        placeholder={t("dependencies.notLinked.search")}
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        slotProps={{ htmlInput: { "aria-label": t("dependencies.notLinked.search") } }}
      />
      <Stack direction="row" sx={{ flexWrap: "wrap" }}>
        <FormControlLabel
          control={<Checkbox size="small" checked={wholeProject} onChange={(e) => setWholeProject(e.target.checked)} />}
          label={<Typography variant="caption">{t("dependencies.notLinked.wholeProject")}</Typography>}
        />
        {wholeProject && (
          <FormControlLabel
            control={<Checkbox size="small" checked={allProjects} onChange={(e) => setAllProjects(e.target.checked)} />}
            label={<Typography variant="caption">{t("dependencies.notLinked.allProjects")}</Typography>}
          />
        )}
      </Stack>
      {canLink && (
        <Typography variant="caption" sx={{ color: "text.secondary" }}>
          {t("dependencies.notLinked.hint")}
        </Typography>
      )}
      <Box sx={{ flex: 1, minHeight: 0, overflowY: "auto" }}>
        {rows.length === 0 ? (
          <Typography variant="body2" sx={{ color: "text.secondary", p: 1 }}>
            {search ? t("dependencies.notLinked.noMatch") : t("dependencies.notLinked.empty")}
          </Typography>
        ) : (
          <List dense disablePadding aria-label={t("dependencies.notLinked.title")}>
            {rows.map((card) => (
              <ListItem
                key={card.id}
                disableGutters
                draggable={canLink}
                data-unlinked-card-id={card.id}
                onDragStart={(e) => {
                  e.dataTransfer.setData(CARD_DRAG_TYPE, JSON.stringify(card));
                  e.dataTransfer.effectAllowed = "copyLink";
                }}
                sx={{
                  borderLeft: `4px solid ${card.typeColor}`,
                  pl: 1,
                  pr: 0.5,
                  py: 0.5,
                  mb: 0.5,
                  bgcolor: "background.paper",
                  borderRadius: 1,
                  cursor: canLink ? "grab" : "default",
                }}
              >
                {/* The ref, the sprint and the buttons share the first line, so the title below gets
                    the full width of the panel and up to two lines. Hovering shows all of it. */}
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", minWidth: 0 }}>
                    <Typography variant="body2" sx={{ fontWeight: 600, whiteSpace: "nowrap" }}>
                      {card.ref}
                    </Typography>
                    <Typography variant="caption" noWrap sx={{ color: "text.secondary", flex: 1, minWidth: 0 }}>
                      {slotOf(card)}
                    </Typography>
                    {canLink && (
                      <>
                        <Tooltip title={t("dependencies.notLinked.add", { ref: card.ref })}>
                          <IconButton size="small" aria-label={t("dependencies.notLinked.add", { ref: card.ref })} onClick={() => onAdd(card)}>
                            <AddCircleOutlineIcon fontSize="small" />
                          </IconButton>
                        </Tooltip>
                        <Tooltip title={t("dependencies.notLinked.linkTo", { ref: card.ref })}>
                          <IconButton size="small" aria-label={t("dependencies.notLinked.linkTo", { ref: card.ref })} onClick={() => onLinkTo(card)}>
                            <LinkIcon fontSize="small" />
                          </IconButton>
                        </Tooltip>
                      </>
                    )}
                  </Stack>
                  <Typography
                    variant="body2"
                    title={card.title}
                    sx={{
                      lineHeight: 1.3,
                      display: "-webkit-box",
                      WebkitLineClamp: 2,
                      WebkitBoxOrient: "vertical",
                      overflow: "hidden",
                      overflowWrap: "anywhere",
                    }}
                  >
                    {card.title}
                  </Typography>
                </Box>
              </ListItem>
            ))}
          </List>
        )}
      </Box>
    </Stack>
  );
}
