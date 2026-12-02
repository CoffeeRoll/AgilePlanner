import { useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router-dom";
import { Chip, IconButton, Stack, Tooltip } from "@mui/material";
import HubIcon from "@mui/icons-material/Hub";
import { useGetDependencyProblemsQuery, useGetProjectQuery } from "../../store/api";
import { dependenciesPath, type DependencyScope } from "../../dependencies/scope";
import { projectFeatures } from "../../features";

/**
 * Whether the project has the dependency graph turned on. The project is already loaded wherever
 * these shortcuts show, so asking for it again costs no request.
 */
function useDependenciesOn(projectId: number): boolean {
  const { data: project } = useGetProjectQuery(projectId);
  return !!project && projectFeatures(project).dependencies;
}

/**
 * "Show dependencies" as an icon, for a bucket header: opens the dependency graph on that sprint or
 * container (Specs/DependencyGraph.md, "Where it lives"). Nothing when the project has it off.
 */
export function ShowDependenciesButton({ projectId, scope }: { projectId: number; scope: DependencyScope }) {
  const { t } = useTranslation();
  if (!useDependenciesOn(projectId)) return null;
  return (
    <Tooltip title={t("dependencies.openPage")}>
      <IconButton size="small" component={RouterLink} to={dependenciesPath(projectId, scope)} aria-label={t("dependencies.openPage")}>
        <HubIcon fontSize="inherit" />
      </IconButton>
    </Tooltip>
  );
}

/**
 * A sprint's dependency problems on its planning-page header: "! 2" for errors and "= 1" for
 * warnings, each opening the sprint's graph with only its problems shown. Nothing when there are
 * none, or when the project has the graph off. Every sprint header asks the same query, so the page
 * makes one request.
 */
export function SprintProblemBadges({ projectId, sprintId }: { projectId: number; sprintId: number }) {
  const { t } = useTranslation();
  const on = useDependenciesOn(projectId);
  const { data: counts = [] } = useGetDependencyProblemsQuery(projectId, { skip: !on });
  const count = counts.find((c) => c.sprintId === sprintId);
  if (!on || !count) return null;
  const to = dependenciesPath(projectId, { kind: "sprint", id: sprintId }, true);
  return (
    <Stack direction="row" spacing={0.5}>
      {count.errors > 0 && (
        <Tooltip title={t("dependencies.badge.errors", { count: count.errors })}>
          <Chip
            size="small"
            color="error"
            component={RouterLink}
            to={to}
            clickable
            label={`! ${count.errors}`}
            aria-label={t("dependencies.badge.errors", { count: count.errors })}
          />
        </Tooltip>
      )}
      {count.warnings > 0 && (
        <Tooltip title={t("dependencies.badge.warnings", { count: count.warnings })}>
          <Chip
            size="small"
            color="warning"
            variant="outlined"
            component={RouterLink}
            to={to}
            clickable
            label={`= ${count.warnings}`}
            aria-label={t("dependencies.badge.warnings", { count: count.warnings })}
          />
        </Tooltip>
      )}
    </Stack>
  );
}
