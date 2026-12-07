import { Navigate, useParams } from "react-router-dom";

/**
 * The address a level's own page had before every level shared the Containers page, kept so
 * bookmarks and shared links still land: `/levels/{levelId}` is that page showing the level
 * (Specs/PlanningLayouts.md, "One page for every level").
 */
export default function LegacyLevelRedirect() {
  const { projectId, levelId } = useParams();
  return <Navigate to={`/projects/${projectId}/containers?level=${encodeURIComponent(levelId ?? "")}`} replace />;
}
