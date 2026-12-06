import { useState } from "react";
import { Box, Fab } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useLocation, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { useGetProjectsQuery } from "../store/api";
import { useIsPhone } from "../hooks/useIsPhone";
import { captureProject } from "../quickAdd";
import { cardPath } from "../labels";
import { prefKeys } from "../prefs";
import { readPref } from "../storage";
import { CaptureDialog } from "./QuickAddDialog";

/**
 * The pages the capture button shows on (Specs/MobileLayout.md D9): the home dashboard, a
 * project's planning page, its board, and a program's dashboard. They are where someone with an
 * idea to write down is likely to be standing.
 */
const CAPTURE_ROUTES = [/^\/$/, /^\/projects\/\d+$/, /^\/projects\/\d+\/(board|dashboard)$/];

/**
 * A floating "+" that opens capture: the one thing a phone is most likely to have been opened
 * for, so it is never more than one tap away.
 *
 * Phones only (Specs/MobileLayout.md D11), so a desktop shows nothing new. It also renders
 * nothing when the user can edit no project, since there would be nowhere to put the card.
 */
export default function CaptureButton() {
  const isPhone = useIsPhone();
  const location = useLocation();
  const navigate = useNavigate();
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const { data: projects = [] } = useGetProjectsQuery(undefined, { skip: !isPhone });

  if (!isPhone || !CAPTURE_ROUTES.some((route) => route.test(location.pathname))) {
    return null;
  }
  const routeProjectId = Number(location.pathname.match(/^\/projects\/(\d+)/)?.[1] ?? 0);
  const projectId = captureProject(projects, routeProjectId, Number(readPref(prefKeys.sidebarProject) ?? 0));
  if (projectId === null) {
    return null;
  }

  return (
    <>
      {/* Room at the end of the page, so the button never sits over the last row. */}
      <Box sx={{ height: 80 }} />
      <Fab
        color="primary"
        aria-label={t("shell.capture")}
        onClick={() => setOpen(true)}
        sx={{
          position: "fixed",
          right: "calc(16px + env(safe-area-inset-right))",
          bottom: "calc(16px + env(safe-area-inset-bottom))",
          zIndex: (theme) => theme.zIndex.speedDial,
        }}
      >
        <AddIcon />
      </Fab>
      <CaptureDialog
        projectId={projectId}
        open={open}
        onClose={() => setOpen(false)}
        onOpenCard={(card) => navigate(cardPath(card))}
      />
    </>
  );
}
