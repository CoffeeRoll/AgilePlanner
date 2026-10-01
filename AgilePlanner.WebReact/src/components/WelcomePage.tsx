import { useState, type FormEvent } from "react";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import ListAltIcon from "@mui/icons-material/ListAlt";
import DirectionsRunIcon from "@mui/icons-material/DirectionsRun";
import BarChartIcon from "@mui/icons-material/BarChart";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import { login } from "../auth";

/**
 * Landing page for unauthenticated users: what the app does, how to get started, and the
 * sign-in form. Self-registration is intentionally not offered - accounts are provisioned
 * by an administrator.
 */
export default function WelcomePage() {
  return (
    <Box sx={{ minHeight: "100vh", bgcolor: "background.default", display: "grid", placeItems: "center", p: 3 }}>
      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: { xs: "1fr", md: "7fr 5fr" },
          gap: 6,
          alignItems: "center",
          maxWidth: 1000,
          width: "100%",
        }}
      >
        {/* Hero / getting started */}
        <Box>
          <Stack
            direction="row"
            spacing={1.5}
            sx={{
              alignItems: "center",
              mb: 1
            }}>
            <ViewKanbanIcon color="primary" sx={{ fontSize: 44 }} />
            <Typography variant="h3" color="primary" sx={{
              fontWeight: 700
            }}>
              AgilePlanner
            </Typography>
          </Stack>
          <Typography
            variant="h6"
            sx={{
              color: "text.secondary",
              mb: 3
            }}>
            Plan, track, and deliver work - kanban boards, sprints, epics, and reports in one place.
          </Typography>

          <Stack spacing={2}>
            <Feature
              icon={<ListAltIcon color="primary" />}
              title="Plan your backlog"
              text="Capture work as tasks, estimate with story points, and break big efforts into epics."
            />
            <Feature
              icon={<DirectionsRunIcon color="primary" />}
              title="Run sprints"
              text="Drag work into time-boxed sprints and track the active sprint on your project board."
            />
            <Feature
              icon={<AccountTreeIcon color="primary" />}
              title="Track dependencies"
              text="Link related work - blockers, prerequisites, and follow-ups - so nothing gets lost."
            />
            <Feature
              icon={<BarChartIcon color="primary" />}
              title="See progress"
              text="Burndown and burnup charts, velocity, and a full archive of completed sprints."
            />
          </Stack>

          <Alert severity="info" sx={{ mt: 3 }}>
            New here? Accounts are provisioned by your administrator - self-registration is not
            available. Once signed in, a project admin adds you to the projects you'll work on.
          </Alert>
        </Box>

        {/* Sign in */}
        <LoginCard />
      </Box>
    </Box>
  );
}

function Feature({ icon, title, text }: { icon: React.ReactNode; title: string; text: string }) {
  return (
    <Stack direction="row" spacing={1.5} sx={{
      alignItems: "flex-start"
    }}>
      <Box sx={{ mt: 0.25 }}>{icon}</Box>
      <Box>
        <Typography sx={{
          fontWeight: 600
        }}>{title}</Typography>
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {text}
        </Typography>
      </Box>
    </Stack>
  );
}

function LoginCard() {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(username.trim(), password);
      // AuthGate's onAuthChange listener flips to the app.
    } catch (err) {
      setError(err instanceof Error ? err.message : "Sign in failed.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <Card elevation={4} sx={{ width: "100%", maxWidth: 400, justifySelf: { xs: "center", md: "end" } }}>
      <CardContent sx={{ p: 3 }}>
        <Typography variant="h5" sx={{
          mb: 0.5
        }}>
          Sign in
        </Typography>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mb: 2
          }}>
          Use the account provided by your administrator.
        </Typography>
        <form onSubmit={submit}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField
              label="Username"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              autoFocus
              autoComplete="username"
              required
            />
            <TextField
              label="Password"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              autoComplete="current-password"
              required
            />
            <Button type="submit" variant="contained" size="large" disabled={busy || !username || !password}>
              {busy ? "Signing in..." : "Sign in"}
            </Button>
          </Stack>
        </form>
      </CardContent>
    </Card>
  );
}
