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
import { useTranslation } from "react-i18next";
import { apiErrorMessage } from "../apiError";
import { useIsPhone } from "../hooks/useIsPhone";
/**
 * Landing page for unauthenticated users: what the app does, how to get started, and the
 * sign-in form. Self-registration is intentionally not offered - accounts are provisioned
 * by an administrator.
 *
 * A phone gets the name, the tagline and the form, on one screen that does not scroll
 * (Specs/MobileLayout.md D8). The feature list and the "new here" note are for a first look at the
 * product, which happens at a desk; the form's own hint already says where an account comes from.
 */
export default function WelcomePage() {
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  if (isPhone) return <PhoneWelcome />;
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
              {t("common.productName")}
            </Typography>
          </Stack>
          <Typography
            variant="h6"
            sx={{
              color: "text.secondary",
              mb: 3
            }}>
            {t("welcome.tagline")}
          </Typography>

          <Stack spacing={2}>
            <Feature
              icon={<ListAltIcon color="primary" />}
              title={t("welcome.features.backlog.title")}
              text={t("welcome.features.backlog.text")}
            />
            <Feature
              icon={<DirectionsRunIcon color="primary" />}
              title={t("welcome.features.sprints.title")}
              text={t("welcome.features.sprints.text")}
            />
            <Feature
              icon={<AccountTreeIcon color="primary" />}
              title={t("welcome.features.dependencies.title")}
              text={t("welcome.features.dependencies.text")}
            />
            <Feature
              icon={<BarChartIcon color="primary" />}
              title={t("welcome.features.progress.title")}
              text={t("welcome.features.progress.text")}
            />
          </Stack>

          <Alert severity="info" sx={{ mt: 3 }}>
            {t("welcome.newHere")}
          </Alert>
        </Box>

        {/* Sign in */}
        <LoginCard />
      </Box>
    </Box>
  );
}

/**
 * The welcome on a phone: the name and tagline over the form, centred in the visible screen.
 * `100dvh` leaves out the browser's own bars, which `100vh` counts, so a page exactly that tall does
 * not scroll by their height. The insets keep it clear of a notch in the installed app.
 */
function PhoneWelcome() {
  const { t } = useTranslation();
  return (
    <Box
      sx={{
        minHeight: "100dvh",
        bgcolor: "background.default",
        display: "flex",
        flexDirection: "column",
        justifyContent: "center",
        alignItems: "center",
        gap: 3,
        pt: "calc(16px + env(safe-area-inset-top))",
        pb: "calc(16px + env(safe-area-inset-bottom))",
        pl: "calc(16px + env(safe-area-inset-left))",
        pr: "calc(16px + env(safe-area-inset-right))",
      }}
    >
      <Box sx={{ textAlign: "center", maxWidth: 400 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", justifyContent: "center" }}>
          <ViewKanbanIcon color="primary" sx={{ fontSize: 36 }} />
          <Typography variant="h4" color="primary" sx={{ fontWeight: 700 }}>
            {t("common.productName")}
          </Typography>
        </Stack>
        <Typography variant="body2" sx={{ color: "text.secondary", mt: 1 }}>
          {t("welcome.tagline")}
        </Typography>
      </Box>
      <LoginCard />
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
  const { t } = useTranslation();  const [username, setUsername] = useState("");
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
      setError(apiErrorMessage(err, t("welcome.signIn.failed")));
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
          {t("welcome.signIn.title")}
        </Typography>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mb: 2
          }}>
          {t("welcome.signIn.hint")}
        </Typography>
        <form onSubmit={submit}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}
            <TextField
              label={t("welcome.signIn.username")}
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              autoFocus
              autoComplete="username"
              required
            />
            <TextField
              label={t("welcome.signIn.password")}
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              autoComplete="current-password"
              required
            />
            <Button type="submit" variant="contained" size="large" disabled={busy || !username || !password}>
              {busy ? t("welcome.signIn.submitting") : t("welcome.signIn.submit")}
            </Button>
          </Stack>
        </form>
      </CardContent>
    </Card>
  );
}
