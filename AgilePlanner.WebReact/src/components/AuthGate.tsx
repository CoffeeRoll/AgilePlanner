import { useEffect, useState, type ReactNode } from "react";
import { Box, CircularProgress } from "@mui/material";
import { ensureSession, isAuthenticated, onAuthChange } from "../auth";
import WelcomePage from "./WelcomePage";

/**
 * Gates the app behind sign-in. On mount it validates/refreshes any stored session; without
 * one, unauthenticated visitors land on the welcome page (in-app login, no hosted redirect).
 */
export default function AuthGate({ children }: { children: ReactNode }) {
  const [ready, setReady] = useState(false);
  const [authed, setAuthed] = useState(isAuthenticated());

  useEffect(() => {
    const unsub = onAuthChange(() => setAuthed(isAuthenticated()));
    ensureSession().then((ok) => {
      setAuthed(ok);
      setReady(true);
    });
    return unsub;
  }, []);

  if (!ready) {
    return (
      <Box sx={{ display: "grid", placeItems: "center", minHeight: "100vh" }}>
        <CircularProgress />
      </Box>
    );
  }

  return authed ? <>{children}</> : <WelcomePage />;
}
