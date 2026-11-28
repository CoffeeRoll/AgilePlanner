import { Navigate, useParams } from "react-router-dom";
import { Typography } from "@mui/material";
import { useTranslation } from "react-i18next";
import { useProjectLevels } from "../projectLevels";

/**
 * The routes the Epics page had, kept so bookmarks and shared links still land
 * (Specs/PlanningLayouts.md, P5). `/epics` and `/epics/none` go to the top level the project uses,
 * the one its epics were on; `/epics/{id}` goes to that container.
 */
export default function LegacyEpicsRedirect() {
  const { projectId, epicId } = useParams();
  const { levels, isLoading } = useProjectLevels(Number(projectId));
  const { t } = useTranslation();

  if (epicId && epicId !== "none") return <Navigate to={`/projects/${projectId}/containers/${epicId}`} replace />;
  if (isLoading) return <Typography sx={{ color: "text.secondary" }}>{t("common.loading")}</Typography>;
  const top = levels.at(-1);
  if (!top) return <Navigate to={`/projects/${projectId}`} replace />;
  return <Navigate to={`/projects/${projectId}/levels/${top.id}${epicId === "none" ? "/none" : ""}`} replace />;
}
