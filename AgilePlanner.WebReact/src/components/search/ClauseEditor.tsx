import { useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Chip,
  FormControlLabel,
  ListSubheader,
  MenuItem,
  Popover,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import { useGetSearchValuesQuery } from "../../store/api";
import { useDebounced } from "../../hooks/useDebounced";
import { DATE_PRESETS, fieldLabel, isDateKind, operatorLabel, pluginHeading, valueLabel } from "../../searchLabels";
import type { SearchFieldDto, SearchNodeDto } from "../../types";

interface Props {
  anchor: HTMLElement;
  fields: SearchFieldDto[];
  /** The clause being edited; none when one is being added. */
  initial?: SearchNodeDto;
  onApply: (clause: SearchNodeDto) => void;
  onRemove?: () => void;
  onClose: () => void;
}

/**
 * The fields in the order the picker lists them: the core fields, then each plugin's under its
 * name (Specs/AdvancedSearch.md D3).
 */
function fieldGroups(fields: SearchFieldDto[]): { heading?: string; fields: SearchFieldDto[] }[] {
  const groups = [{ heading: undefined as string | undefined, fields: fields.filter((f) => !f.plugin) }];
  for (const field of fields) {
    if (!field.plugin) continue;
    const provider = field.plugin.provider;
    const group = groups.find((g) => g.fields[0]?.plugin?.provider === provider);
    if (group) group.fields.push(field);
    else groups.push({ heading: pluginHeading(field.plugin), fields: [field] });
  }
  return groups;
}

/** How many values an operator takes: none, one, two, or any number. */
const arity = (op: string) => (op === "has" ? 0 : op === "between" ? 2 : op === "in" ? "many" : 1);

/**
 * One filter, built by picking rather than typing (Specs/AdvancedSearch.md D3): a field, a
 * condition from the ones the field takes, and values in the picker its kind calls for. People,
 * sprints, tags and cards are suggested from what the caller can read; dates get a calendar and
 * relative days; fixed sets are offered whole.
 */
export default function ClauseEditor({ anchor, fields, initial, onApply, onRemove, onClose }: Props) {
  const { t } = useTranslation();
  const titleId = useId();
  const [fieldKey, setFieldKey] = useState(initial?.field ?? "");
  const [op, setOp] = useState(initial?.op ?? "");
  const [values, setValues] = useState<string[]>(initial?.values ?? []);
  const [pending, setPending] = useState("");
  const [negate, setNegate] = useState(initial?.negate ?? false);
  const field = fields.find((f) => f.key === fieldKey);

  const chooseField = (key: string) => {
    const next = fields.find((f) => f.key === key);
    setFieldKey(key);
    setOp(next?.operators[0] ?? "in");
    setValues([]);
    setPending("");
  };

  const chooseOp = (next: string) => {
    setOp(next);
    const count = arity(next);
    setValues((v) => (count === 0 ? [] : count === "many" ? v.filter(Boolean) : Array.from({ length: count }, (_, i) => v[i] ?? "")));
  };

  const count = arity(op);
  // A value typed but not yet entered counts, so Apply does what it looks like it will.
  const chosen = count === "many" && pending.trim() ? [...values, pending.trim()] : values.map((v) => v.trim());
  const ready =
    !!field && !!op && (count === 0 || (count === "many" ? chosen.length > 0 : chosen.length === count && chosen.every(Boolean)));

  const apply = () => {
    if (ready) onApply({ field: fieldKey, op, values: count === 0 ? [] : chosen, negate });
  };

  return (
    <Popover
      open
      anchorEl={anchor}
      onClose={onClose}
      anchorOrigin={{ vertical: "bottom", horizontal: "left" }}
      transformOrigin={{ vertical: "top", horizontal: "left" }}
      // A popover is no landmark of its own: named as a dialog, a screen reader says that an
      // editor opened and which one, rather than landing on its first field unannounced.
      slotProps={{ paper: { role: "dialog", "aria-labelledby": titleId } }}
    >
      <Box
        component="form"
        onSubmit={(e) => {
          e.preventDefault();
          apply();
        }}
        sx={{ p: 2, width: 380, maxWidth: "calc(100vw - 32px)" }}
      >
        <Typography id={titleId} variant="subtitle2" sx={{ mb: 1.5 }}>
          {initial ? t("search.editor.editTitle") : t("search.editor.addTitle")}
        </Typography>
        <Stack spacing={1.5}>
          <TextField
            select
            size="small"
            label={t("search.editor.field")}
            value={fieldKey}
            onChange={(e) => chooseField(e.target.value)}
            autoFocus={!initial}
          >
            {/* A select's children must be the options themselves, so the groups are flattened. */}
            {fieldGroups(fields).flatMap((group) => [
              ...(group.heading ? [<ListSubheader key={`group:${group.fields[0]?.key}`}>{group.heading}</ListSubheader>] : []),
              ...group.fields.map((f) => (
                <MenuItem key={f.key} value={f.key}>
                  {fieldLabel(f.key, fields)}
                </MenuItem>
              )),
            ])}
          </TextField>
          {field && field.operators.length > 1 && (
            <TextField select size="small" label={t("search.editor.condition")} value={op} onChange={(e) => chooseOp(e.target.value)}>
              {field.operators.map((o) => (
                <MenuItem key={o} value={o}>
                  {operatorLabel(o, field.kind)}
                </MenuItem>
              ))}
            </TextField>
          )}
          {field && count === "many" && (
            <ManyValues field={field} values={values} onChange={setValues} pending={pending} onPendingChange={setPending} />
          )}
          {field && count === 1 && (
            <OneValue
              field={field}
              label={op === "contains" ? t("search.editor.words") : t("search.editor.value")}
              value={values[0] ?? ""}
              onChange={(v) => setValues([v])}
            />
          )}
          {field && count === 2 && (
            <Stack direction="row" spacing={1}>
              <OneValue field={field} label={t("search.editor.from")} value={values[0] ?? ""} onChange={(v) => setValues([v, values[1] ?? ""])} />
              <OneValue field={field} label={t("search.editor.to")} value={values[1] ?? ""} onChange={(v) => setValues([values[0] ?? "", v])} />
            </Stack>
          )}
          {field && (
            <FormControlLabel
              control={<Checkbox size="small" checked={negate} onChange={(e) => setNegate(e.target.checked)} />}
              label={t("search.editor.exclude")}
            />
          )}
        </Stack>
        <Stack direction="row" spacing={1} sx={{ mt: 2, justifyContent: "flex-end" }}>
          {onRemove && (
            <Button color="error" onClick={onRemove} sx={{ mr: "auto" }}>
              {t("search.editor.remove")}
            </Button>
          )}
          <Button onClick={onClose}>{t("search.editor.cancel")}</Button>
          <Button type="submit" variant="contained" disabled={!ready}>
            {t("search.editor.apply")}
          </Button>
        </Stack>
      </Box>
    </Popover>
  );
}

interface Option {
  value: string;
  label: string;
  detail?: string | null;
}

/** A field's fixed values, keywords and relative days, then whatever the data suggests for what is typed. */
function useOptions(field: SearchFieldDto, typed: string): Option[] {
  const { t } = useTranslation();
  const search = useDebounced(typed.trim());
  const { data: found = [] } = useGetSearchValuesQuery({ field: field.key, search }, { skip: !field.suggested });
  return useMemo(
    () => [
      ...field.values.map((v) => ({ value: v, label: valueLabel(field, v) })),
      ...field.keywords.map((k) => ({ value: k, label: valueLabel(field, k) })),
      ...(isDateKind(field.kind) ? DATE_PRESETS.map((p) => ({ value: p.value, label: t(p.labelKey) })) : []),
      ...found.map((s) => ({ value: s.value, label: s.value, detail: s.detail })),
    ],
    [field, found, t],
  );
}

const matches = (option: Option | undefined, typed: string) => {
  if (!typed) return true;
  const part = typed.toLowerCase();
  return [option?.value, option?.label, option?.detail].some((s) => s?.toLowerCase().includes(part));
};

function ManyValues({
  field,
  values,
  onChange,
  pending,
  onPendingChange,
}: {
  field: SearchFieldDto;
  values: string[];
  onChange: (values: string[]) => void;
  pending: string;
  onPendingChange: (text: string) => void;
}) {
  const { t } = useTranslation();
  const options = useOptions(field, pending);
  const byValue = useMemo(() => new Map(options.map((o) => [o.value, o])), [options]);
  return (
    <Autocomplete
      multiple
      freeSolo
      size="small"
      options={options.map((o) => o.value)}
      value={values}
      onChange={(_, next) => onChange(next.map((v) => v.trim()).filter(Boolean))}
      inputValue={pending}
      onInputChange={(_, text, reason) => {
        if (reason !== "reset") onPendingChange(text);
        else onPendingChange("");
      }}
      filterOptions={(all, state) => all.filter((v) => matches(byValue.get(v), state.inputValue))}
      getOptionLabel={(v) => byValue.get(v)?.label ?? v}
      renderOption={(props, v) => {
        const { key, ...rest } = props;
        const option = byValue.get(v);
        return (
          <li key={key} {...rest}>
            <Box>
              <Typography variant="body2">{option?.label ?? v}</Typography>
              {option?.detail && (
                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                  {option.detail}
                </Typography>
              )}
            </Box>
          </li>
        );
      }}
      renderValue={(selected, getItemProps) =>
        selected.map((v, index) => {
          const { key, ...rest } = getItemProps({ index });
          return <Chip key={key} size="small" label={valueLabel(field, v)} {...rest} />;
        })
      }
      renderInput={(params) => <TextField {...params} label={t("search.editor.values")} helperText={t("search.editor.valuesHint")} />}
    />
  );
}

function OneValue({
  field,
  label,
  value,
  onChange,
}: {
  field: SearchFieldDto;
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  if (isDateKind(field.kind)) return <DateValue field={field} label={label} value={value} onChange={onChange} />;
  if (field.kind === "number" || field.kind === "hours") {
    // A plugin's number can be any number; the core ones are counts and times.
    const input = field.plugin
      ? { step: "any", inputMode: "decimal" as const }
      : { min: 0, step: field.kind === "hours" ? 0.25 : 1, inputMode: "decimal" as const };
    return (
      <TextField
        size="small"
        fullWidth
        type="number"
        label={label}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        slotProps={{ htmlInput: input }}
      />
    );
  }
  if (field.kind === "text") {
    return <TextField size="small" fullWidth label={label} value={value} onChange={(e) => onChange(e.target.value)} />;
  }
  return <OneOption field={field} label={label} value={value} onChange={onChange} />;
}

function OneOption({
  field,
  label,
  value,
  onChange,
}: {
  field: SearchFieldDto;
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  const options = useOptions(field, value);
  const byValue = useMemo(() => new Map(options.map((o) => [o.value, o])), [options]);
  return (
    <Autocomplete
      freeSolo
      fullWidth
      size="small"
      options={options.map((o) => o.value)}
      value={value}
      onChange={(_, next) => onChange(next ?? "")}
      inputValue={value}
      // The input shows the value as the search writes it; a pick's label would not read back.
      onInputChange={(_, text, reason) => {
        if (reason !== "reset") onChange(text);
      }}
      filterOptions={(all, state) => all.filter((v) => matches(byValue.get(v), state.inputValue === value ? "" : state.inputValue))}
      renderOption={(props, v) => {
        const { key, ...rest } = props;
        const option = byValue.get(v);
        return (
          <li key={key} {...rest}>
            <Box>
              <Typography variant="body2">{option?.label ?? v}</Typography>
              {option?.detail && (
                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                  {option.detail}
                </Typography>
              )}
            </Box>
          </li>
        );
      }}
      renderInput={(params) => <TextField {...params} label={label} />}
    />
  );
}

const ISO_DAY = /^\d{4}-\d{2}-\d{2}$/;

/** A calendar for a day, or one of the days that move with today. */
function DateValue({
  field,
  label,
  value,
  onChange,
}: {
  field: SearchFieldDto;
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useTranslation();
  const relative = [
    ...field.keywords.filter((k) => k === "today").map((k) => ({ value: k, label: valueLabel(field, k) })),
    ...DATE_PRESETS.map((p) => ({ value: p.value, label: t(p.labelKey) })),
  ];
  return (
    <Box sx={{ flex: 1, minWidth: 0 }}>
      <TextField
        size="small"
        fullWidth
        type="date"
        label={label}
        value={ISO_DAY.test(value) ? value : ""}
        onChange={(e) => onChange(e.target.value)}
        slotProps={{ inputLabel: { shrink: true } }}
      />
      <Typography variant="caption" component="div" sx={{ mt: 1, mb: 0.5, color: "text.secondary" }}>
        {t("search.editor.presets")}
      </Typography>
      <Stack direction="row" useFlexGap spacing={0.5} sx={{ flexWrap: "wrap" }}>
        {relative.map((r) => (
          <Chip
            key={r.value}
            size="small"
            label={r.label}
            color={value.toLowerCase() === r.value ? "primary" : "default"}
            variant={value.toLowerCase() === r.value ? "filled" : "outlined"}
            onClick={() => onChange(r.value)}
            aria-pressed={value.toLowerCase() === r.value}
          />
        ))}
      </Stack>
    </Box>
  );
}
