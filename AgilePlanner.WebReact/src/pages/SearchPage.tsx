import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import { Box, Stack, ToggleButton, ToggleButtonGroup, Typography } from "@mui/material";
import type { CardDto } from "../types";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import BasicSearch from "../components/search/BasicSearch";
import AdvancedSearch from "../components/search/AdvancedSearch";

type Kind = "basic" | "advanced";

/**
 * The search page: everything the caller can read, searched one of two ways.
 *
 * - **Basic**, the default: a term (title or ref) and a filter each for project, type, state,
 *   assignee and tag. The top bar's quick search hands its words over here, as `?q=`.
 * - **Advanced** (Specs/AdvancedSearch.md): any field, with "any of" groups, built from filter
 *   chips or typed. Its search is `?query=`, so a link to one opens it, and Back returns to the
 *   previous one.
 */
export default function SearchPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const [selected, setSelected] = useState<CardDto | null>(null);
  const kind: Kind = params.has("query") ? "advanced" : "basic";

  return (
    <Box>
      <Stack direction="row" spacing={2} useFlexGap sx={{ alignItems: "center", justifyContent: "space-between", flexWrap: "wrap", mb: 1 }}>
        <Typography variant="h4">{t("search.title")}</Typography>
        <ToggleButtonGroup
          size="small"
          exclusive
          value={kind}
          onChange={(_, next: Kind | null) => next && setParams(next === "advanced" ? { query: "" } : {})}
          aria-label={t("search.kind.label")}
        >
          <ToggleButton value="basic">{t("search.kind.basic")}</ToggleButton>
          <ToggleButton value="advanced">{t("search.kind.advanced")}</ToggleButton>
        </ToggleButtonGroup>
      </Stack>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {kind === "advanced" ? t("search.advanced.intro") : t("search.intro")}
      </Typography>

      {kind === "advanced" ? (
        <AdvancedSearch
          query={params.get("query") ?? ""}
          onQueryChange={(query) => setParams({ query })}
          onOpen={setSelected}
        />
      ) : (
        <BasicSearch initialTerm={params.get("q") ?? ""} onOpen={setSelected} />
      )}

      <ResponsiveCardEditor card={selected} onClose={() => setSelected(null)} />
    </Box>
  );
}
