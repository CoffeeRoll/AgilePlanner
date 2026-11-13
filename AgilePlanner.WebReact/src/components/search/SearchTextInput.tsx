import { useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { Button, InputAdornment, ListItemText, MenuItem, MenuList, Paper, Popper, TextField } from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import { useGetSearchValuesQuery } from "../../store/api";
import { useDebounced } from "../../hooks/useDebounced";
import { completeKey, completeValue, TEXT_FIELD, tokenAt, type SearchToken } from "../../searchQuery";
import { DATE_PRESETS, fieldLabel, isDateKind, valueLabel } from "../../searchLabels";
import type { SearchFieldDto } from "../../types";

interface Props {
  value: string;
  onChange: (text: string) => void;
  /** Runs what has been typed. */
  onSubmit: () => void;
  fields: SearchFieldDto[];
  invalid: boolean;
}

interface Suggestion {
  /** A key completes to `key:` and waits for a value; a value completes the word. */
  kind: "key" | "value";
  insert: string;
  label: string;
  detail?: string | null;
}

const MAX_SUGGESTIONS = 8;

const startsWith = (text: string, prefix: string) => text.toLowerCase().startsWith(prefix.toLowerCase());
const includes = (text: string | null | undefined, part: string) =>
  !!text && text.toLowerCase().includes(part.toLowerCase());

/**
 * The search as text, with suggestions for the word being typed (Specs/AdvancedSearch.md D2, D3):
 * field keys while a key is typed, and its values after the colon, from the field's fixed values,
 * its keywords and the caller's data.
 *
 * A combobox in the ARIA sense: the list is announced, arrows move through it, Tab or Enter on a
 * highlighted entry picks it, and Escape closes it. Enter with nothing highlighted runs the search,
 * so a suggestion never gets in the way of someone who already knows what to type.
 */
export default function SearchTextInput({ value, onChange, onSubmit, fields, invalid }: Props) {
  const { t } = useTranslation();
  const listId = useId();
  const inputRef = useRef<HTMLInputElement | null>(null);
  const [anchor, setAnchor] = useState<HTMLDivElement | null>(null);
  const [cursor, setCursor] = useState(value.length);
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(-1);

  const token = useMemo(() => tokenAt(value, cursor), [value, cursor]);
  const suggestions = useSuggestions(token, fields);
  const showing = open && suggestions.length > 0;

  const moveCursor = (to: number) => {
    setCursor(to);
    requestAnimationFrame(() => inputRef.current?.setSelectionRange(to, to));
  };

  const pick = (suggestion: Suggestion) => {
    if (!token) return;
    const next = suggestion.kind === "key" ? completeKey(value, token, suggestion.insert) : completeValue(value, token, suggestion.insert);
    onChange(next.text);
    moveCursor(next.cursor);
    setActive(-1);
    // A key is only half a word: keep the list open for its values.
    setOpen(suggestion.kind === "key");
  };

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (showing) {
      if (e.key === "ArrowDown" || e.key === "ArrowUp") {
        e.preventDefault();
        const step = e.key === "ArrowDown" ? 1 : -1;
        setActive((a) => (a + step + suggestions.length + (a < 0 && step < 0 ? 1 : 0)) % suggestions.length);
        return;
      }
      if ((e.key === "Enter" && active >= 0) || e.key === "Tab") {
        e.preventDefault();
        pick(suggestions[Math.max(active, 0)]);
        return;
      }
      if (e.key === "Escape") {
        e.preventDefault();
        setOpen(false);
        return;
      }
    }
    if (e.key === "Enter") {
      e.preventDefault();
      setOpen(false);
      onSubmit();
    }
  };

  return (
    <div ref={setAnchor}>
      <TextField
        fullWidth
        autoFocus
        error={invalid}
        placeholder={t("search.advanced.placeholder")}
        value={value}
        inputRef={inputRef}
        onChange={(e) => {
          onChange(e.target.value);
          setCursor(e.target.selectionStart ?? e.target.value.length);
          setActive(-1);
          setOpen(true);
        }}
        onSelect={(e) => setCursor((e.target as HTMLInputElement).selectionStart ?? 0)}
        onKeyDown={onKeyDown}
        onBlur={() => setOpen(false)}
        slotProps={{
          input: {
            startAdornment: (
              <InputAdornment position="start">
                <SearchIcon />
              </InputAdornment>
            ),
            endAdornment: (
              <InputAdornment position="end">
                <Button size="small" onClick={onSubmit}>
                  {t("search.run")}
                </Button>
              </InputAdornment>
            ),
          },
          htmlInput: {
            role: "combobox",
            "aria-label": t("search.label"),
            "aria-autocomplete": "list",
            "aria-expanded": showing,
            "aria-controls": showing ? listId : undefined,
            "aria-activedescendant": showing && active >= 0 ? `${listId}-${active}` : undefined,
            spellCheck: false,
            autoComplete: "off",
          },
        }}
      />
      <Popper
        open={showing}
        anchorEl={anchor}
        placement="bottom-start"
        sx={{ zIndex: (theme) => theme.zIndex.modal, width: anchor?.clientWidth }}
      >
        <Paper elevation={4} sx={{ mt: 0.5, maxHeight: 320, overflowY: "auto" }}>
          <MenuList id={listId} role="listbox" aria-label={t("search.suggestions")} dense>
            {suggestions.map((s, i) => (
              <MenuItem
                key={`${s.kind}:${s.insert}`}
                id={`${listId}-${i}`}
                role="option"
                aria-selected={i === active}
                selected={i === active}
                // Down, not click: a click would blur the input first, which closes the list.
                onMouseDown={(e) => {
                  e.preventDefault();
                  pick(s);
                }}
              >
                <ListItemText primary={s.label} secondary={s.detail} />
              </MenuItem>
            ))}
          </MenuList>
        </Paper>
      </Popper>
    </div>
  );
}

/**
 * What to offer for the word being typed. `has:` takes the fields that can be empty, `sort:` the
 * sortable ones (a "-" before one sorts it descending), and any other key its own values.
 */
function useSuggestions(token: SearchToken | null, fields: SearchFieldDto[]): Suggestion[] {
  const { t } = useTranslation();
  const key = token?.key?.toLowerCase() ?? null;
  const field = key ? fields.find((f) => f.key.toLowerCase() === key) : undefined;
  const search = useDebounced(field?.suggested ? (token?.prefix ?? "") : "");
  const { data: found = [] } = useGetSearchValuesQuery(
    { field: field?.key ?? "", search },
    { skip: !field?.suggested },
  );

  return useMemo(() => {
    if (!token) return [];
    const prefix = token.prefix;

    if (token.key === null) {
      if (!prefix) return [];
      const keys = [...fields.filter((f) => f.key !== TEXT_FIELD).map((f) => f.key), "has", "sort"];
      return keys
        .filter((k) => startsWith(k, prefix) && k.toLowerCase() !== prefix.toLowerCase())
        .slice(0, MAX_SUGGESTIONS)
        .map((k) => ({
          kind: "key" as const,
          insert: k,
          label: `${k}:`,
          detail: k === "has" || k === "sort" ? null : fieldLabel(k, fields),
        }));
    }

    if (key === "has") {
      return fields
        .filter((f) => f.operators.includes("has") && startsWith(f.key, prefix))
        .slice(0, MAX_SUGGESTIONS)
        .map((f) => ({ kind: "value" as const, insert: f.key, label: f.key, detail: t("search.hasSuggestion", { field: fieldLabel(f.key, fields) }) }));
    }

    if (key === "sort") {
      const desc = prefix.startsWith("-");
      const name = desc ? prefix.slice(1) : prefix;
      return fields
        .filter((f) => f.sortable && startsWith(f.key, name))
        .slice(0, MAX_SUGGESTIONS)
        .map((f) => ({
          kind: "value" as const,
          insert: (desc ? "-" : "") + f.key,
          label: (desc ? "-" : "") + f.key,
          detail: t("search.sortSuggestion", { field: fieldLabel(f.key, fields) }),
        }));
    }

    if (!field) return [];
    const offered: Suggestion[] = [
      ...field.values.map((v) => ({ kind: "value" as const, insert: v, label: v, detail: valueLabel(field, v) })),
      ...field.keywords.map((k) => ({ kind: "value" as const, insert: k, label: k, detail: valueLabel(field, k) })),
      ...(isDateKind(field.kind)
        ? DATE_PRESETS.map((p) => ({ kind: "value" as const, insert: p.value, label: p.value, detail: t(p.labelKey) }))
        : []),
      ...found.map((s) => ({ kind: "value" as const, insert: s.value, label: s.value, detail: s.detail })),
    ];
    return offered
      .filter((s) => !prefix || includes(s.insert, prefix) || includes(s.detail, prefix))
      .filter((s) => s.insert.toLowerCase() !== prefix.toLowerCase())
      .slice(0, MAX_SUGGESTIONS);
  }, [token, key, field, fields, found, t]);
}
