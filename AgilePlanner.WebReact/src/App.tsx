import { BrowserRouter, Routes, Route, Navigate } from "react-router-dom";
import AppLayout from "./components/AppLayout";
import DashboardPage from "./pages/DashboardPage";
import ProjectsPage from "./pages/ProjectsPage";
import ProjectDetailPage from "./pages/ProjectDetailPage";
import ProjectSettingsPage from "./pages/ProjectSettingsPage";
import BoardPage from "./pages/BoardPage";
import ArchivePage from "./pages/ArchivePage";
import ReportsPage from "./pages/ReportsPage";
import SprintsPage from "./pages/SprintsPage";
import EpicsPage from "./pages/EpicsPage";
import PokerPage from "./pages/PokerPage";
import GanttPage from "./pages/GanttPage";
import ProfilePage from "./pages/ProfilePage";

export default function App() {
  return (
    <BrowserRouter>
      <AppLayout>
        <Routes>
          <Route path="/" element={<DashboardPage />} />
          <Route path="/projects" element={<ProjectsPage />} />
          <Route path="/projects/:projectId" element={<ProjectDetailPage />} />
          <Route path="/projects/:projectId/settings" element={<ProjectSettingsPage />} />
          <Route path="/projects/:projectId/sprints" element={<SprintsPage />} />
          <Route path="/projects/:projectId/epics" element={<EpicsPage />} />
          <Route path="/projects/:projectId/poker" element={<PokerPage />} />
          <Route path="/projects/:projectId/gantt" element={<GanttPage />} />
          <Route path="/projects/:projectId/archive" element={<ArchivePage />} />
          <Route path="/projects/:projectId/reports" element={<ReportsPage />} />
          <Route path="/boards/:boardId" element={<BoardPage />} />
          <Route path="/profile" element={<ProfilePage />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </AppLayout>
    </BrowserRouter>
  );
}
