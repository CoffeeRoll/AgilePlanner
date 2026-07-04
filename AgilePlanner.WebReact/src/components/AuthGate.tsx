import { useEffect, useState, type ReactNode } from "react";
import { useDispatch } from "react-redux";
import { Box, CircularProgress } from "@mui/material";
import { currentUsername, ensureSession, isAuthenticated, onAuthChange } from "../auth";
import { api } from "../store/api";
import WelcomePage from "./WelcomePage";

/**
 * Gates the app behind sign-in. On mount it validates/refreshes any stored session; without
 * one, unauthenticated visitors land on the welcome page (in-app login, no hosted redirect).
 */
export default function AuthGate({ children }: { children: ReactNode }) {
  const dispatch = useDispatch();
  const [ready, setReady] = useState(false);
  const [authed, setAuthed] = useState(isAuthenticated());

  useEffect(() => {
    // Auth events also fire on routine token refreshes, so key the cache reset on the
    // session identity: when the signed-in user changes (logout, or logging in as someone
    // else), drop every cached query so the new session never sees the old user's data.
    let lastUser = currentUsername();
    const unsub = onAuthChange(() => {
      const user = currentUsername();
      if (user !== lastUser) {
        lastUser = user;
        dispatch(api.util.resetApiState());
      }
      setAuthed(isAuthenticated());
    });
    ensureSession().then((ok) => {
      setAuthed(ok);
      setReady(true);
    });
    return unsub;
  }, [dispatch]);

  if (!ready) {
    return (
      <Box sx={{ display: "grid", placeItems: "center", minHeight: "100vh" }}>
        <CircularProgress />
      </Box>
    );
  }

  return authed ? <>{children}</> : <WelcomePage />;
}
