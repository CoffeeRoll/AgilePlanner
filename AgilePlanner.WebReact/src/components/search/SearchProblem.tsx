import { Box, Typography } from "@mui/material";

interface Props {
  /** The search the server refused, which the span is a position in. */
  query: string;
  message: string;
  /** Where it went wrong, when the server could say. */
  span: { at: number; length: number } | null;
}

/**
 * Why a search was refused, with the part that is wrong underlined (Specs/AdvancedSearch.md D2).
 *
 * The search is repeated below the bar rather than marked inside it, so the underline stays put
 * while the search is edited, and the bar can scroll without the two drifting apart. A refused
 * search shows no results at all: dropping the part that could not be read would show a broader
 * result that looks like the right one.
 */
export default function SearchProblem({ query, message, span }: Props) {
  const at = span && span.at <= query.length ? span.at : null;
  const end = at === null ? 0 : Math.min(query.length, at + Math.max(span!.length, 1));
  return (
    <Box role="alert" sx={{ mt: 1 }}>
      <Typography variant="body2" sx={{ color: "error.main" }}>
        {message}
      </Typography>
      {at !== null && query.length > 0 && (
        <Typography
          component="div"
          variant="body2"
          sx={{ mt: 0.5, fontFamily: "monospace", whiteSpace: "pre-wrap", wordBreak: "break-all", color: "text.secondary" }}
        >
          {query.slice(0, at)}
          <Box
            component="mark"
            sx={{
              bgcolor: "transparent",
              color: "error.main",
              fontWeight: 600,
              textDecorationLine: "underline",
              textDecorationStyle: "wavy",
              textDecorationColor: "currentColor",
              // An error at the very end (an unclosed quote) still needs something to underline.
              pr: end === at ? 1 : 0,
            }}
          >
            {query.slice(at, end)}
          </Box>
          {query.slice(end)}
        </Typography>
      )}
    </Box>
  );
}
