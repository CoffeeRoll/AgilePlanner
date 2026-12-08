import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Badge, Box, Collapse, IconButton, Stack, type SxProps, type Theme } from "@mui/material";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import { useIsPhone } from "../hooks/useIsPhone";

/** A list page's filter row as it was before phones tucked it away: one wrapping row. */
const ROW: SxProps<Theme> = { flexWrap: "wrap", mb: 1.5, alignItems: "center" };

/**
 * A list page's search and filters (Specs/MobileLayout.md D13). On a desktop it is the row the page
 * always had: `primary` and then the rest, wrapping, with the page's own `spacing` and `sx`.
 *
 * On a phone only `primary`, usually the search field, stays in view, with an arrow beside it that
 * opens the rest below ({@link PhoneFilters}).
 */
export default function FilterBar({
  primary,
  children,
  active,
  spacing = 1,
  sx = ROW,
}: {
  /** Always shown: the search field, or the page's main control when it has no search. */
  primary: ReactNode;
  /** The filters, sorts and view switches a phone tucks away. */
  children: ReactNode;
  /** Whether a tucked filter differs from its default, marked on the arrow while they are closed. */
  active?: boolean;
  /** The desktop row's spacing and styles, as the page had them. */
  spacing?: number;
  sx?: SxProps<Theme>;
}) {
  const isPhone = useIsPhone();
  if (isPhone) {
    return (
      <PhoneFilters primary={primary} active={active} sx={{ mb: 1.5 }}>
        {children}
      </PhoneFilters>
    );
  }
  return (
    <Stack direction="row" spacing={spacing} useFlexGap sx={sx}>
      {primary}
      {children}
    </Stack>
  );
}

/**
 * The phone's shape of a filter row, for a page whose desktop row is not {@link FilterBar}'s:
 * `primary` with an arrow to its right, and the rest in a wrapping row that opens below it. They
 * start closed, so a list shows its first rows rather than its filters. While closed, a dot on the
 * arrow says a tucked filter is narrowing the list.
 */
export function PhoneFilters({
  primary,
  children,
  active,
  sx,
}: {
  primary: ReactNode;
  children: ReactNode;
  active?: boolean;
  sx?: SxProps<Theme>;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  return (
    <Box sx={sx}>
      <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
        <Box sx={{ flexGrow: 1, minWidth: 0, display: "flex", flexWrap: "wrap", gap: 1, alignItems: "center" }}>
          {primary}
        </Box>
        <IconButton
          onClick={() => setOpen((o) => !o)}
          aria-expanded={open}
          aria-label={open ? t("common.filters.hide") : t("common.filters.show")}
        >
          <Badge variant="dot" color="primary" invisible={!active || open}>
            <ExpandMoreIcon
              sx={{ transition: "transform 150ms", transform: open ? "rotate(180deg)" : "none" }}
            />
          </Badge>
        </IconButton>
      </Stack>
      <Collapse in={open} unmountOnExit>
        <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap", alignItems: "center", pt: 1.5 }}>
          {children}
        </Stack>
      </Collapse>
    </Box>
  );
}
