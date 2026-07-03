import { useEffect, useState, type ReactNode } from "react";
import {
  AppBar,
  Box,
  Collapse,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  ListSubheader,
  Stack,
  Toolbar,
  Typography,
} from "@mui/material";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import MenuIcon from "@mui/icons-material/Menu";
import SpaceDashboardIcon from "@mui/icons-material/SpaceDashboard";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import ListAltIcon from "@mui/icons-material/ListAlt";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import DirectionsRunIcon from "@mui/icons-material/DirectionsRun";
import BarChartIcon from "@mui/icons-material/BarChart";
import InventoryIcon from "@mui/icons-material/Inventory2";
import SettingsIcon from "@mui/icons-material/Settings";
import StyleIcon from "@mui/icons-material/Style";
import LogoutIcon from "@mui/icons-material/Logout";
import { Link as RouterLink, useLocation } from "react-router-dom";
import { logout } from "../auth";
import { useGetBoardQuery, useGetBoardsByProjectQuery, useGetMeQuery, useGetProjectsQuery } from "../store/api";
import { ProjectRole, type ProjectDto } from "../types";
import { projectFeatures } from "../features";
import UserAvatar from "./UserAvatar";

const DRAWER_WIDTH = 240;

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
  const { data: me } = useGetMeQuery();
  const displayName = me ? `${me.firstName ?? ""} ${me.lastName ?? ""}`.trim() || me.username : "";
  const { data: projects = [] } = useGetProjectsQuery();

  // Resolve the project context from the route (boards resolve their project via the API)
  // so the routed project's section auto-expands.
  const projectMatch = location.pathname.match(/^\/projects\/(\d+)/);
  const boardMatch = location.pathname.match(/^\/boards\/(\d+)/);
  const routeBoardId = boardMatch ? Number(boardMatch[1]) : 0;
  const { data: routeBoard } = useGetBoardQuery(routeBoardId, { skip: !boardMatch });
  const routeProjectId = projectMatch ? Number(projectMatch[1]) : routeBoard?.projectId ?? 0;

  const [expandedId, setExpandedId] = useState<number | null>(null);
  useEffect(() => {
    if (routeProjectId) setExpandedId(routeProjectId);
  }, [routeProjectId]);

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

        {projects.length > 0 && (
          <>
            <Divider />
            <List
              dense
              subheader={
                <ListSubheader component="div" sx={{ lineHeight: "32px" }}>
                  Your projects
                </ListSubheader>
              }
            >
              {projects.map((p) => (
                <SidebarProject
                  key={p.id}
                  project={p}
                  expanded={expandedId === p.id}
                  onToggle={() => setExpandedId(expandedId === p.id ? null : p.id)}
                  onNavigate={onNavigate}
                  pathname={location.pathname}
                />
              ))}
            </List>
          </>
        )}
      </Box>

      <Divider />
      <List>
        <ListItem disablePadding>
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

interface SidebarProjectProps {
  project: ProjectDto;
  expanded: boolean;
  onToggle: () => void;
  onNavigate: () => void;
  pathname: string;
}

/** One assigned project in the sidebar: name row + collapsible project navigation.
 * Items are filtered by the project type's feature set. */
function SidebarProject({ project, expanded, onToggle, onNavigate, pathname }: SidebarProjectProps) {
  // Board link needs the project's primary board; only fetched while expanded.
  const { data: boards = [] } = useGetBoardsByProjectQuery(project.id, { skip: !expanded });
  const primaryBoard = boards[0];
  const isAdmin = project.myRole === ProjectRole.Admin;
  const features = projectFeatures(project.type);
  const base = `/projects/${project.id}`;
  const onBoardOfProject = primaryBoard != null && pathname === `/boards/${primaryBoard.id}`;

  const subItems = [
    { label: "Planning", icon: <ListAltIcon fontSize="small" />, to: base, selected: pathname === base },
    ...(primaryBoard
      ? [{ label: "Board", icon: <ViewKanbanIcon fontSize="small" />, to: `/boards/${primaryBoard.id}`, selected: onBoardOfProject }]
      : []),
    ...(features.epics
      ? [{ label: "Epics", icon: <AccountTreeIcon fontSize="small" />, to: `${base}/epics`, selected: pathname === `${base}/epics` }]
      : []),
    ...(features.sprints
      ? [{ label: "Sprints", icon: <DirectionsRunIcon fontSize="small" />, to: `${base}/sprints`, selected: pathname === `${base}/sprints` }]
      : []),
    ...(features.poker
      ? [{ label: "Poker", icon: <StyleIcon fontSize="small" />, to: `${base}/poker`, selected: pathname === `${base}/poker` }]
      : []),
    ...(features.reports
      ? [{ label: "Reports", icon: <BarChartIcon fontSize="small" />, to: `${base}/reports`, selected: pathname === `${base}/reports` }]
      : []),
    ...(features.sprints
      ? [{ label: "Archive", icon: <InventoryIcon fontSize="small" />, to: `${base}/archive`, selected: pathname === `${base}/archive` }]
      : []),
    ...(isAdmin
      ? [{ label: "Settings", icon: <SettingsIcon fontSize="small" />, to: `${base}/settings`, selected: pathname === `${base}/settings` }]
      : []),
  ];

  return (
    <>
      <ListItem
        disablePadding
        secondaryAction={
          <IconButton size="small" edge="end" onClick={onToggle} aria-label={expanded ? "Collapse" : "Expand"}>
            {expanded ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
          </IconButton>
        }
      >
        <ListItemButton
          component={RouterLink}
          to={base}
          onClick={onNavigate}
          selected={!expanded && pathname.startsWith(base)}
          sx={{ pr: 6 }}
        >
          <ListItemText
            primary={project.name}
            secondary={project.key}
            primaryTypographyProps={{ noWrap: true, fontWeight: 600, variant: "body2" }}
            secondaryTypographyProps={{ variant: "caption" }}
          />
        </ListItemButton>
      </ListItem>
      <Collapse in={expanded} timeout="auto" unmountOnExit>
        <List dense disablePadding>
          {subItems.map((item) => (
            <ListItem key={item.label} disablePadding>
              <ListItemButton
                component={RouterLink}
                to={item.to}
                selected={item.selected}
                onClick={onNavigate}
                sx={{ pl: 4 }}
              >
                <ListItemIcon sx={{ minWidth: 32 }}>{item.icon}</ListItemIcon>
                <ListItemText primary={item.label} primaryTypographyProps={{ variant: "body2" }} />
              </ListItemButton>
            </ListItem>
          ))}
        </List>
      </Collapse>
    </>
  );
}
