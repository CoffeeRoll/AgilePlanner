import { Fragment, useEffect, useState, type ReactNode } from "react";
import { Box, CircularProgress } from "@mui/material";
import { useGetMyPreferencesQuery } from "../store/api";
import { BASE_LOCALE, i18n, pseudoActive } from "../i18n";
import { settledLocale } from "../i18n/negotiate";
import { PSEUDO_LOCALE } from "../i18n/pseudo";

/**
 * Settles the app's locale before the app renders, and renders all of it again when the locale
 * changes (Specs/Internationalization.md 5.1).
 *
 * Waiting costs one request at startup, and buys a first screen that is already in the right
 * language instead of one that switches a moment later.
 *
 * Inside AuthGate because the first source, the user's saved choice, needs a session, and so does
 * the list of locales the deployment supports, which arrives with it. Signed out, the welcome page
 * is in en-US.
 */
export default function LocaleGate({ children }: { children: ReactNode }) {
  const { data, isError } = useGetMyPreferencesQuery();
  // The pseudo-locale is a testing switch, so it wins over the user's choice while it is on.
  const target = pseudoActive ? PSEUDO_LOCALE : settledLocale(data, isError, navigator.languages);
  const [applied, setApplied] = useState<string | null>(null);

  useEffect(() => {
    if (target === null) return;
    let live = true;
    void i18n.changeLanguage(target).finally(() => {
      if (live) setApplied(target);
    });
    return () => {
      live = false;
    };
  }, [target]);

  // Back to the starting locale on sign-out, so the welcome page is not left in the last user's
  // language.
  useEffect(() => {
    return () => {
      void i18n.changeLanguage(BASE_LOCALE);
    };
  }, []);

  // Only the first answer is waited for. After that, the old locale stays on screen until the new
  // one is ready, rather than the app vanishing behind a spinner.
  if (applied === null) {
    return (
      <Box sx={{ display: "grid", placeItems: "center", minHeight: "100vh" }}>
        <CircularProgress />
      </Box>
    );
  }

  // Keyed on the locale, so a change remounts the app rather than re-rendering it. A date in a
  // useMemo, or a chart's axis labels, would otherwise keep the old locale until their data
  // changed. A change is rare and deliberate, and a remount is a fair price for none of that.
  return <Fragment key={applied}>{children}</Fragment>;
}
