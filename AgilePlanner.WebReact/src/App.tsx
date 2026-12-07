import { Suspense, lazy } from "react";
import { BrowserRouter, Routes, Route, Navigate } from "react-router-dom";
import { Box, CircularProgress } from "@mui/material";
import AppLayout from "./components/AppLayout";
import NotOnPhone from "./components/NotOnPhone";
import { DEPENDENCY_GRAPH_ON_PHONES } from "./phonePages";
import { pluginRoutes } from "./plugin-registry";

// Every page is its own chunk: the initial load ships only the shell + the visited page,
// instead of one bundle with every feature (charts, gantt, pipelines...) up front.
const DashboardPage = lazy(() => import("./pages/DashboardPage"));
const ProjectDetailPage = lazy(() => import("./pages/ProjectDetailPage"));
const ProjectMembersPage = lazy(() => import("./pages/ProjectMembersPage"));
const ProjectSettingsPage = lazy(() => import("./pages/ProjectSettingsPage"));
const BoardPage = lazy(() => import("./pages/BoardPage"));
const ArchivePage = lazy(() => import("./pages/ArchivePage"));
const ReportsPage = lazy(() => import("./pages/ReportsPage"));
const SprintsPage = lazy(() => import("./pages/SprintsPage"));
const SprintDetailPage = lazy(() => import("./pages/SprintDetailPage"));
const ContainersPage = lazy(() => import("./pages/ContainersPage"));
const ContainerPage = lazy(() => import("./pages/ContainerPage"));
const LegacyEpicsRedirect = lazy(() => import("./pages/LegacyEpicsRedirect"));
const LegacyLevelRedirect = lazy(() => import("./pages/LegacyLevelRedirect"));
const RequirementsPage = lazy(() => import("./pages/RequirementsPage"));
const RequirementEditorPage = lazy(() => import("./pages/RequirementEditorPage"));
const TestPlansPage = lazy(() => import("./pages/TestPlansPage"));
const TestPlanEditorPage = lazy(() => import("./pages/TestPlanEditorPage"));
const TestPlanRunsPage = lazy(() => import("./pages/TestPlanRunsPage"));
const TestRunPage = lazy(() => import("./pages/TestRunPage"));
const TimelinePage = lazy(() => import("./pages/TimelinePage"));
const DependenciesPage = lazy(() => import("./pages/DependenciesPage"));
const ProgramDashboardPage = lazy(() => import("./pages/ProgramDashboardPage"));
const SearchPage = lazy(() => import("./pages/SearchPage"));
const CardDetailPage = lazy(() => import("./pages/CardDetailPage"));
const ProfilePage = lazy(() => import("./pages/ProfilePage"));
const SystemSettingsPage = lazy(() => import("./pages/SystemSettingsPage"));
const PluginBrowsePage = lazy(() => import("./pages/PluginBrowsePage"));

function PageLoading() {
  return (
    <Box sx={{ display: "flex", justifyContent: "center", mt: 8 }}>
      <CircularProgress />
    </Box>
  );
}

export default function App() {
  return (
    <BrowserRouter>
      <AppLayout>
        <Suspense fallback={<PageLoading />}>
          <Routes>
            <Route path="/" element={<DashboardPage />} />
            {/* The Projects page folded into the dashboard; keep old links working. */}
            <Route path="/projects" element={<Navigate to="/" replace />} />
            <Route path="/projects/:projectId" element={<ProjectDetailPage />} />
            <Route path="/projects/:projectId/team" element={<ProjectMembersPage />} />
            <Route path="/projects/:projectId/settings" element={<NotOnPhone><ProjectSettingsPage /></NotOnPhone>} />
            <Route path="/projects/:projectId/sprints" element={<SprintsPage />} />
            <Route path="/projects/:projectId/sprints/:sprintId" element={<SprintDetailPage />} />
            {/* Every container on one page, narrowed to a level by ?level= with the level's id,
                since a level can be renamed. A level's "none" is what sits in no container on it.
                The Epics page's and the old per-level pages' routes redirect here. */}
            <Route path="/projects/:projectId/containers" element={<ContainersPage />} />
            <Route path="/projects/:projectId/levels/:levelId" element={<LegacyLevelRedirect />} />
            <Route path="/projects/:projectId/levels/:levelId/none" element={<ContainerPage />} />
            <Route path="/projects/:projectId/containers/:cardId" element={<ContainerPage />} />
            <Route path="/projects/:projectId/epics" element={<LegacyEpicsRedirect />} />
            <Route path="/projects/:projectId/epics/:epicId" element={<LegacyEpicsRedirect />} />
            <Route path="/projects/:projectId/requirements" element={<RequirementsPage />} />
            <Route path="/projects/:projectId/requirements/:requirementId" element={<RequirementEditorPage />} />
            <Route path="/projects/:projectId/testplans" element={<TestPlansPage />} />
            <Route path="/projects/:projectId/testplans/:planId" element={<TestPlanEditorPage />} />
            <Route path="/projects/:projectId/testplans/:planId/runs" element={<TestPlanRunsPage />} />
            <Route path="/projects/:projectId/testruns/:runId" element={<TestRunPage />} />
            {/* Pages owned by plugins. Declared by the plugin alongside the nav item that
                points at it, so core neither imports nor names them. One that stays off phones
                gets the same note as core's desk pages. */}
            {pluginRoutes.map(({ path, Component, hideOnPhone }) => (
              <Route
                key={path}
                path={`/projects/:projectId${path}`}
                element={hideOnPhone ? <NotOnPhone><Component /></NotOnPhone> : <Component />}
              />
            ))}
            {/* One timeline editor for both kinds of project; /gantt is the legacy alias. Phones do
                not get the timelines, settings or the archive (Specs/MobileLayout.md D12):
                NotOnPhone shows them a note instead. Nor do they get the dependency page, unless
                DEPENDENCY_GRAPH_ON_PHONES is turned on. */}
            <Route path="/projects/:projectId/gantt" element={<NotOnPhone><TimelinePage /></NotOnPhone>} />
            <Route path="/projects/:projectId/timeline" element={<NotOnPhone><TimelinePage /></NotOnPhone>} />
            <Route
              path="/projects/:projectId/dependencies"
              element={DEPENDENCY_GRAPH_ON_PHONES ? <DependenciesPage /> : <NotOnPhone><DependenciesPage /></NotOnPhone>}
            />
            <Route path="/projects/:projectId/dashboard" element={<ProgramDashboardPage />} />
            <Route path="/projects/:projectId/archive" element={<NotOnPhone><ArchivePage /></NotOnPhone>} />
            <Route path="/projects/:projectId/reports" element={<ReportsPage />} />
            <Route path="/projects/:projectId/board" element={<BoardPage />} />
            <Route path="/search" element={<SearchPage />} />
            {/* Accepts the readable ref (/cards/LAND-1) or the raw id (/cards/137). */}
            <Route path="/cards/:cardRef" element={<CardDetailPage />} />
            <Route path="/profile" element={<ProfilePage />} />
            <Route path="/system" element={<NotOnPhone><SystemSettingsPage /></NotOnPhone>} />
            {/* Browsing plugins is its own task, and needs room for search and filters. */}
            <Route path="/system/plugins" element={<NotOnPhone><PluginBrowsePage /></NotOnPhone>} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </Suspense>
      </AppLayout>
    </BrowserRouter>
  );
}
