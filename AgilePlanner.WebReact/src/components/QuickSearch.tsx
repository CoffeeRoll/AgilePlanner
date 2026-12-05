import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";import {
  Box,
  CircularProgress,
  ClickAwayListener,
  InputAdornment,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Popper,
  TextField,
  Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import { useSearchCardsQuery } from "../store/api";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import CardTypeChip from "./CardTypeChip";
import { useDebounced } from "../hooks/useDebounced";
import ResponsiveCardEditor from "./ResponsiveCardEditor";

/**
 * The top-bar quick search: a cross-project typeahead over title and card ref ("AGILE-123").
 * Picking a result opens the card right here; Enter (or "Advanced search") goes to the
 * /search page with the query carried over.
 *
 * With no props it is the desktop field. A phone opens it across the whole top bar
 * (`PhoneSearchBar`): full width, focused at once, and closed again when it has done its job.
 */
export default function QuickSearch({
  fullWidth = false,
  autoFocus = false,
  onDone,
}: {
  /** Fill the space it is given, rather than the desktop's fixed widths. */
  fullWidth?: boolean;
  autoFocus?: boolean;
  /** Called once the search has led somewhere: the results page, or a card that was closed again. */
  onDone?: () => void;
} = {}) {
  const navigate = useNavigate();
  const { t } = useTranslation();  const [term, setTerm] = useState("");
  const [focused, setFocused] = useState(false);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [anchor, setAnchor] = useState<HTMLDivElement | null>(null);

  const debounced = useDebounced(term);
  const active = debounced.trim().length >= 2;
  const { data: results = [], isFetching } = useSearchCardsQuery(
    { search: debounced.trim(), limit: 8 },
    { skip: !active },
  );

  const open = focused && term.trim().length >= 2;

  const goAllResults = () => {
    setFocused(false);
    navigate(`/search?q=${encodeURIComponent(term.trim())}`);
    onDone?.();
  };

  const pick = (card: CardDto) => {
    setFocused(false);
    setSelected(card);
  };

  return (
    <ClickAwayListener onClickAway={() => setFocused(false)}>
      <Box ref={setAnchor} sx={{ width: fullWidth ? "100%" : { xs: 180, sm: 320, md: 420 } }}>
        <TextField
          size="small"
          fullWidth
          placeholder={t("shell.search.placeholder")}
          value={term}
          onChange={(e) => setTerm(e.target.value)}
          autoFocus={autoFocus}
          onFocus={() => setFocused(true)}
          onKeyDown={(e) => {
            if (e.key === "Enter" && term.trim().length > 0) goAllResults();
            if (e.key === "Escape") setFocused(false);
          }}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon fontSize="small" sx={{ color: "inherit", opacity: 0.7 }} />
                </InputAdornment>
              ),
              endAdornment: isFetching ? (
                <InputAdornment position="end">
                  <CircularProgress size={14} color="inherit" />
                </InputAdornment>
              ) : undefined,
              sx: { color: "inherit" },
            },
          }}
          sx={{
            // Legible on the colored app bar in both themes.
            "& .MuiOutlinedInput-root": {
              bgcolor: "rgba(255,255,255,0.15)",
              "& fieldset": { borderColor: "rgba(255,255,255,0.3)" },
              "&:hover fieldset": { borderColor: "rgba(255,255,255,0.5)" },
            },
            "& input::placeholder": { color: "inherit", opacity: 0.7 },
          }}
        />
        <Popper open={open} anchorEl={anchor} placement="bottom-start" sx={{ zIndex: (t) => t.zIndex.modal }}>
          <Paper elevation={6} sx={{ width: anchor?.clientWidth ?? 420, mt: 0.5, overflow: "hidden" }}>
            <List dense disablePadding>
              {results.map((c) => (
                <ListItemButton key={c.id} onClick={() => pick(c)}>
                  <ListItemText
                    primary={
                      <Box sx={{ display: "flex", alignItems: "center", gap: 1, minWidth: 0 }}>
                        <CardTypeChip card={c} sx={{ flexShrink: 0 }} />
                        <Typography
                          variant="caption"
                          sx={{
                            color: "text.secondary",
                            flexShrink: 0
                          }}>
                          {cardRef(c)}
                        </Typography>
                        <Typography variant="body2" noWrap>
                          {c.title}
                        </Typography>
                      </Box>
                    }
                  />
                </ListItemButton>
              ))}
              {results.length === 0 && !isFetching && active && (
                <Typography
                  variant="body2"
                  sx={{
                    color: "text.secondary",
                    px: 2,
                    py: 1.5
                  }}>
                  {t("shell.search.noMatches")}
                </Typography>
              )}
              <ListItemButton onClick={goAllResults} sx={{ borderTop: 1, borderColor: "divider" }}>
                <ListItemText
                  primary={
                    <Typography variant="body2" color="primary">
                      {t("shell.search.allResults")}
                    </Typography>
                  }
                />
              </ListItemButton>
            </List>
          </Paper>
        </Popper>

        {/* The card opens over the search, so the search waits for it to close before it is done. */}
        <ResponsiveCardEditor
          card={selected}
          onClose={() => {
            setSelected(null);
            onDone?.();
          }}
        />
      </Box>
    </ClickAwayListener>
  );
}
