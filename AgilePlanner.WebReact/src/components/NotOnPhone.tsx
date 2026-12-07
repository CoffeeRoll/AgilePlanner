import type { ReactNode } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import { Box, Button, Typography } from "@mui/material";
import DesktopWindowsOutlinedIcon from "@mui/icons-material/DesktopWindowsOutlined";
import { useTranslation } from "react-i18next";
import { useIsPhone } from "../hooks/useIsPhone";

/**
 * A page phones do not get (Specs/MobileLayout.md D12). On a desktop it is the page; on a phone it
 * is a note that the page needs a bigger screen, with the way back to the project, or to the
 * dashboard outside one. The page itself is not rendered there, so its chunk is not loaded either.
 */
export default function NotOnPhone({ children }: { children: ReactNode }) {
  const isPhone = useIsPhone();
  const { t } = useTranslation();
  const { projectId } = useParams();
  if (!isPhone) return <>{children}</>;
  return (
    <Box sx={{ textAlign: "center", mt: 6, px: 2 }}>
      <DesktopWindowsOutlinedIcon sx={{ fontSize: 48, color: "text.secondary" }} />
      <Typography variant="h6" component="h1" sx={{ mt: 1 }}>
        {t("shell.notOnPhone.title")}
      </Typography>
      <Typography variant="body2" sx={{ color: "text.secondary", mt: 1, mb: 3 }}>
        {t("shell.notOnPhone.body")}
      </Typography>
      <Button variant="contained" component={RouterLink} to={projectId ? `/projects/${projectId}` : "/"}>
        {projectId ? t("shell.notOnPhone.toProject") : t("shell.notOnPhone.toDashboard")}
      </Button>
    </Box>
  );
}
