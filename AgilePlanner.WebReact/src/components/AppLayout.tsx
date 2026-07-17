import { useEffect, useState, type ReactNode } from "react";
import {
  AppBar,
  Box,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  ListSubheader,
  MenuItem,
  Stack,
  TextField,
  Toolbar,
  Tooltip,
  Typography,
} from "@mui/material";
import MenuIcon from "@mui/icons-material/Menu";
import AdminPanelSettingsIcon from "@mui/icons-material/AdminPanelSettings";
import DarkModeIcon from "@mui/icons-material/DarkMode";
import LightModeIcon from "@mui/icons-material/LightMode";
import SpaceDashboardIcon from "@mui/icons-material/SpaceDashboard";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import ListAltIcon from "@mui/icons-material/ListAlt";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import DirectionsRunIcon from "@mui/icons-material/DirectionsRun";
import BarChartIcon from "@mui/icons-material/BarChart";
import GroupsIcon from "@mui/icons-material/Groups";
import FactCheckIcon from "@mui/icons-material/FactCheck";
import ChecklistIcon from "@mui/icons-material/Checklist";
import InventoryIcon from "@mui/icons-material/Inventory2";
import SettingsIcon from "@mui/icons-material/Settings";
import StyleIcon from "@mui/icons-material/Style";
import ViewTimelineIcon from "@mui/icons-material/ViewTimeline";
import LogoutIcon from "@mui/icons-material/Logout";
import { Link as RouterLink, useLocation, useNavigate } from "react-router-dom";
import { logout } from "../auth";
import { useGetBoardQuery, useGetBoardsByProjectQuery, useGetMeQuery, useGetProjectsQuery } from "../store/api";
import { ProjectRole, ProjectType, type ProjectDto } from "../types";
import { projectFeatures } from "../features";
import { pluginNavItems } from "../plugins";
import { useThemeMode } from "./ThemeModeProvider";
import UserAvatar from "./UserAvatar";
import { prefKeys } from "../prefs";

const DRAWER_WIDTH = 240;

/** The last project shown in the sidebar, restored on the next visit. */
const LAST_PROJECT_KEY = prefKeys.sidebarProject;

export default function AppLayout({ children }: { children: ReactNode }) {
  const [mobileOpen, setMobileOpen] = useState(false);

  const drawer = <SidebarContent onNavigate={() => setMobileOpen(false)} />;

  return (
    <Box sx={{ display: "flex", minHeight: "100vh", bgcolor: "background.default" }}>
      {/* Slim app bar on mobile only; desktop relies on the permanent sidebar. */}
      <AppBar position="fixed" sx={{ display: { md: "none" } }}>
        <Toolbar>
          <IconButton color="inherit" edge="start" onClick={() => setMobileOpen(true)} aria-label="Open navigation">
            <MenuIcon />
          </IconButton>
          <ViewKanbanIcon sx={{ ml: 1, mr: 1 }} />
          <Typography variant="h6" fontWeight={600}>
            AgilePlanner
          </Typography>
        </Toolbar>
      </AppBar>

      <Box component="nav" sx={{ width: { md: DRAWER_WIDTH }, flexShrink: { md: 0 } }}>
        <Drawer
          variant="temporary"
          open={mobileOpen}
          onClose={() => setMobileOpen(false)}
          ModalProps={{ keepMounted: true }}
          sx={{ display: { xs: "block", md: "none" }, "& .MuiDrawer-paper": { width: DRAWER_WIDTH } }}
        >
          {drawer}
        </Drawer>
        <Drawer
          variant="permanent"
          open
          sx={{
            display: { xs: "none", md: "block" },
            "& .MuiDrawer-paper": { width: DRAWER_WIDTH, boxSizing: "border-box", borderRight: 1, borderColor: "divider" },
          }}
        >
          {drawer}
        </Drawer>
      </Box>

      <Box component="main" sx={{ flexGrow: 1, p: 3, width: { md: `calc(100% - ${DRAWER_WIDTH}px)` } }}>
        {/* Spacer so content clears the fixed mobile app bar. */}
        <Toolbar sx={{ display: { md: "none" } }} />
        {children}
      </Box>
    </Box>
  );
}

function SidebarContent({ onNavigate }: { onNavigate: () => void }) {
  const location = useLocation();
  const navigate = useNavigate();
  const { mode: themeMode, toggle: toggleTheme } = useThemeMode();
  const { data: me } = useGetMeQuery();
  const displayName = me ? `${me.firstName ?? ""} ${me.lastName ?? ""}`.trim() || me.username : "";
  const { data: projects = [] } = useGetProjectsQuery();

  // Only assigned projects are switch targets; public projects are reached via the Projects page.
  const assigned = projects.filter((p) => p.myRole != null);

  // Resolve the project context from the route (boards resolve their project via the API).
  const projectMatch = location.pathname.match(/^\/projects\/(\d+)/);
  const boardMatch = location.pathname.match(/^\/boards\/(\d+)/);
  const routeBoardId = boardMatch ? Number(boardMatch[1]) : 0;
  const { data: routeBoard } = useGetBoardQuery(routeBoardId, { skip: !boardMatch });
  const routeProjectId = projectMatch ? Number(projectMatch[1]) : routeBoard?.projectId ?? 0;

  // One project at a time: the routed one wins, else the last one used, else the first assigned.
  const [lastId, setLastId] = useState<number>(() => Number(localStorage.getItem(LAST_PROJECT_KEY) ?? 0));
  useEffect(() => {
    if (routeProjectId) {
      localStorage.setItem(LAST_PROJECT_KEY, String(routeProjectId));
      setLastId(routeProjectId);
    }
  }, [routeProjectId]);

  const currentId =
    routeProjectId ||
    (projects.some((p) => p.id === lastId) ? lastId : 0) ||
    assigned[0]?.id ||
    0;
  const current = projects.find((p) => p.id === currentId) ?? null;

  const switchProject = (id: number) => {
    localStorage.setItem(LAST_PROJECT_KEY, String(id));
    setLastId(id);
    navigate(`/projects/${id}`);
    onNavigate();
  };

  const items = [
    {
      label: "Dashboard",
      icon: <SpaceDashboardIcon />,
      to: "/",
      selected: location.pathname === "/",
    },
    {
      label: "Projects",
      icon: <ViewKanbanIcon />,
      to: "/projects",
      selected: location.pathname === "/projects",
    },
    // System administration — realm admins only (the server enforces it too).
    ...(me?.isSystemAdmin
      ? [{
          label: "System",
          icon: <AdminPanelSettingsIcon />,
          to: "/system",
          selected: location.pathname === "/system",
        }]
      : []),
  ];

  return (
    <Box sx={{ display: "flex", flexDirection: "column", height: "100%" }}>
      <Toolbar>
        <Stack direction="row" spacing={1} alignItems="center">
          <ViewKanbanIcon color="primary" />
          <Typography variant="h6" fontWeight={700} color="primary">
            AgilePlanner
          </Typography>
        </Stack>
      </Toolbar>
      <Divider />

      <Box sx={{ flexGrow: 1, overflowY: "auto" }}>
        <List>
          {items.map((item) => (
            <ListItem key={item.label} disablePadding>
              <ListItemButton component={RouterLink} to={item.to} selected={item.selected} onClick={onNavigate}>
                <ListItemIcon sx={{ minWidth: 40 }}>{item.icon}</ListItemIcon>
                <ListItemText primary={item.label} />
              </ListItemButton>
            </ListItem>
          ))}
        </List>

        {(current || assigned.length > 0) && (
          <>
            <Divider />
            <List
              dense
              subheader={
                <ListSubheader component="div" sx={{ lineHeight: "32px" }}>
                  Project
                </ListSubheader>
              }
            >
              <Stack direction="row" spacing={0.5} alignItems="center" sx={{ px: 2, pb: 1 }}>
                <TextField
                  select
                  size="small"
                  value={current ? String(current.id) : ""}
                  onChange={(e) => switchProject(Number(e.target.value))}
                  aria-label="Switch project"
                  sx={{ flex: 1, minWidth: 0 }}
                >
                  {/* A public project reached from the Projects page is shown while viewed,
                      but only assigned projects are offered as switch targets. */}
                  {current && current.myRole == null && (
                    <MenuItem value={String(current.id)} disabled>
                      {current.key} · {current.name} (read-only)
                    </MenuItem>
                  )}
                  {assigned.map((p) => (
                    <MenuItem key={p.id} value={String(p.id)}>
                      {p.key} · {p.name}
                    </MenuItem>
                  ))}
                </TextField>
                {/* Project settings sits beside the picker (admin only) instead of taking a
                    nav row, keeping the menu short enough to avoid a scrollbar. */}
                {current && current.myRole === ProjectRole.Admin && (
                  <Tooltip title="Project settings">
                    <IconButton
                      component={RouterLink}
                      to={`/projects/${current.id}/settings`}
                      onClick={onNavigate}
                      color={location.pathname === `/projects/${current.id}/settings` ? "primary" : "default"}
                      size="small"
                      aria-label="Project settings"
                    >
                      <SettingsIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                )}
              </Stack>
              {current && <ProjectNav project={current} pathname={location.pathname} onNavigate={onNavigate} />}
            </List>
          </>
        )}
      </Box>

      <Divider />
      <List>
        {/* Profile row with the light/dark toggle beside it, so the theme switch doesn't
            take its own row. */}
        <ListItem
          disablePadding
          secondaryAction={
            <Tooltip title={themeMode === "dark" ? "Light mode" : "Dark mode"}>
              <IconButton edge="end" onClick={toggleTheme} aria-label="Toggle light/dark mode">
                {themeMode === "dark" ? <LightModeIcon /> : <DarkModeIcon />}
              </IconButton>
            </Tooltip>
          }
        >
          <ListItemButton
            component={RouterLink}
            to="/profile"
            selected={location.pathname === "/profile"}
            onClick={onNavigate}
          >
            <ListItemIcon sx={{ minWidth: 40 }}>
              <UserAvatar name={displayName} imageUrl={me?.profileImageUrl} size={28} tooltip={false} />
            </ListItemIcon>
            <ListItemText primary={displayName || "Profile"} secondary="Settings" />
          </ListItemButton>
        </ListItem>
        <ListItem disablePadding>
          <ListItemButton onClick={logout}>
            <ListItemIcon sx={{ minWidth: 40 }}>
              <LogoutIcon />
            </ListItemIcon>
            <ListItemText primary="Log out" />
          </ListItemButton>
        </ListItem>
      </List>
    </Box>
  );
}

/** Navigation for the sidebar's current project, filtered by the project type's feature set. */
function ProjectNav({ project, pathname, onNavigate }: { project: ProjectDto; pathname: string; onNavigate: () => void }) {
  const isProgram = project.type === ProjectType.Program;
  const { data: boards = [] } = useGetBoardsByProjectQuery(project.id, { skip: isProgram });
  // The project-level board (sprint boards also appear in this list).
  const primaryBoard = boards.find((b) => b.sprintId == null) ?? boards[0];
  const features = projectFeatures(project);
  const base = `/projects/${project.id}`;
  const onBoardOfProject = primaryBoard != null && pathname === `/boards/${primaryBoard.id}`;

  // Programs are planning/visibility only: Timeline, Dashboard, Reports, Team.
  if (isProgram) {
    const programItems = [
      { label: "Timeline", icon: <ViewTimelineIcon fontSize="small" />, to: `${base}/timeline`, selected: pathname === `${base}/timeline` },
      { label: "Dashboard", icon: <SpaceDashboardIcon fontSize="small" />, to: `${base}/dashboard`, selected: pathname === `${base}/dashboard` },
      { label: "Reports", icon: <BarChartIcon fontSize="small" />, to: `${base}/reports`, selected: pathname === `${base}/reports` },
      { label: "Team", icon: <GroupsIcon fontSize="small" />, to: `${base}/team`, selected: pathname === `${base}/team` },
    ];
    return (
      <>
        {programItems.map((item) => (
          <ListItem key={item.label} disablePadding>
            <ListItemButton component={RouterLink} to={item.to} selected={item.selected} onClick={onNavigate} sx={{ pl: 3 }}>
              <ListItemIcon sx={{ minWidth: 32 }}>{item.icon}</ListItemIcon>
              <ListItemText primary={item.label} slotProps={{ primary: { variant: "body2" } }} />
            </ListItemButton>
          </ListItem>
        ))}
      </>
    );
  }

  // Ordered most-used first (orders 10..120 leave room for plugin items to slot between).
  // Feature-gated entries drop out when the feature is off. Plugin-contributed items
  // (e.g. the pipelines plugin's "Pipelines") are merged in by their declared order.
  const coreItems = [
    ...(primaryBoard
      ? [{ order: 10, label: "Board", icon: <ViewKanbanIcon fontSize="small" />, to: `/boards/${primaryBoard.id}`, selected: onBoardOfProject }]
      : []),
    { order: 20, label: "Planning", icon: <ListAltIcon fontSize="small" />, to: base, selected: pathname === base },
    ...(features.sprints
      ? [{ order: 30, label: "Sprints", icon: <DirectionsRunIcon fontSize="small" />, to: `${base}/sprints`, selected: pathname === `${base}/sprints` }]
      : []),
    ...(features.epics
      ? [{ order: 40, label: "Epics", icon: <AccountTreeIcon fontSize="small" />, to: `${base}/epics`, selected: pathname === `${base}/epics` }]
      : []),
    ...(features.gantt
      ? [{ order: 50, label: "Timeline", icon: <ViewTimelineIcon fontSize="small" />, to: `${base}/gantt`, selected: pathname === `${base}/gantt` }]
      : []),
    { order: 60, label: "Requirements", icon: <FactCheckIcon fontSize="small" />, to: `${base}/requirements`, selected: pathname === `${base}/requirements` },
    ...(features.reports
      ? [{ order: 70, label: "Reports", icon: <BarChartIcon fontSize="small" />, to: `${base}/reports`, selected: pathname === `${base}/reports` }]
      : []),
    ...(features.poker
      ? [{ order: 80, label: "Poker", icon: <StyleIcon fontSize="small" />, to: `${base}/poker`, selected: pathname === `${base}/poker` }]
      : []),
    ...(features.testPlans
      ? [{ order: 90, label: "Test plans", icon: <ChecklistIcon fontSize="small" />, to: `${base}/testplans`, selected: pathname === `${base}/testplans` }]
      : []),
    ...(features.sprints
      ? [{ order: 110, label: "Archive", icon: <InventoryIcon fontSize="small" />, to: `${base}/archive`, selected: pathname === `${base}/archive` }]
      : []),
    { order: 120, label: "Team", icon: <GroupsIcon fontSize="small" />, to: `${base}/team`, selected: pathname === `${base}/team` },
    // Settings lives beside the project picker (see SidebarContent), not as a nav row.
  ];
  const subItems = [
    ...coreItems,
    ...pluginNavItems
      .filter((item) => item.isVisible?.(project) ?? true)
      .map((item) => ({
        order: item.order,
        label: item.label,
        icon: item.icon,
        to: `${base}${item.path}`,
        selected: pathname === `${base}${item.path}`,
      })),
  ].sort((a, b) => a.order - b.order);

  return (
    <>
      {subItems.map((item) => (
        <ListItem key={item.label} disablePadding>
          <ListItemButton
            component={RouterLink}
            to={item.to}
            selected={item.selected}
            onClick={onNavigate}
            sx={{ pl: 3 }}
          >
            <ListItemIcon sx={{ minWidth: 32 }}>{item.icon}</ListItemIcon>
            <ListItemText primary={item.label} slotProps={{ primary: { variant: "body2" } }} />
          </ListItemButton>
        </ListItem>
      ))}
    </>
  );
}
