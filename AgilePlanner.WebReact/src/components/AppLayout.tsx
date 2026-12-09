import { useEffect, useState, type ReactNode } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { ON_ITS_SIDE, PHONE_TOP_BAR, useIsPhone } from "../hooks/useIsPhone";
import {
  Alert,
  AppBar,
  Box,
  Button,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  ListSubheader,
  Menu,
  MenuItem,
  Stack,
  Toolbar,
  Tooltip,
  Typography,
} from "@mui/material";
import MenuIcon from "@mui/icons-material/Menu";
import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import ManageSearchIcon from "@mui/icons-material/ManageSearch";
import SearchIcon from "@mui/icons-material/Search";
import AdminPanelSettingsIcon from "@mui/icons-material/AdminPanelSettings";
import DarkModeIcon from "@mui/icons-material/DarkMode";
import LightModeIcon from "@mui/icons-material/LightMode";
import SpaceDashboardIcon from "@mui/icons-material/SpaceDashboard";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import ListAltIcon from "@mui/icons-material/ListAlt";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import HubIcon from "@mui/icons-material/Hub";
import DirectionsRunIcon from "@mui/icons-material/DirectionsRun";
import BarChartIcon from "@mui/icons-material/BarChart";
import GroupsIcon from "@mui/icons-material/Groups";
import FactCheckIcon from "@mui/icons-material/FactCheck";
import ChecklistIcon from "@mui/icons-material/Checklist";
import InventoryIcon from "@mui/icons-material/Inventory2";
import SettingsIcon from "@mui/icons-material/Settings";
import ViewTimelineIcon from "@mui/icons-material/ViewTimeline";
import LogoutIcon from "@mui/icons-material/Logout";
import { Link as RouterLink, useLocation } from "react-router-dom";
import { useTranslation } from "react-i18next";import { logout } from "../auth";
import { useGetBoardsByProjectQuery, useGetMeQuery, useGetProjectQuery, useGetProjectsQuery } from "../store/api";
import { apiErrorMessage } from "../apiError";
import { useProjectLevels } from "../projectLevels";
import { projectBoard, projectBoardPath } from "../boards";
import { ProjectRole, ProjectType, type ProjectDto } from "../types";
import { projectFeatures } from "../features";
import { labelOf, pluginNavItems } from "../plugin-registry";
import { DEPENDENCY_GRAPH_ON_PHONES, shownOn, type PhoneHideable } from "../phonePages";
import { useThemeMode } from "./ThemeModeProvider";
import UserAvatar from "./UserAvatar";
import QuickSearch from "./QuickSearch";
import PhoneSearchBar from "./PhoneSearchBar";
import BannerStrip from "./BannerStrip";
import PartnerAppsMenu from "./PartnerAppsMenu";
import CaptureButton from "./CaptureButton";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";

const DRAWER_WIDTH = 240;
const DRAWER_WIDTH_COLLAPSED = 60;

/** The last project shown in the sidebar, restored on the next visit. */
const LAST_PROJECT_KEY = prefKeys.sidebarProject;

export default function AppLayout({ children }: { children: ReactNode }) {
  const { t } = useTranslation();  const [mobileOpen, setMobileOpen] = useState(false);
  // The banner strip is part of the FIXED top bar, so everything below it is cleared by
  // spacers rather than by document flow. The strip reports its height as banners are added,
  // dismissed, or wrap on a narrow window; a fixed guess would overlap or gap the page.
  const [bannerHeight, setBannerHeight] = useState(0);
  // Desktop-only icon-rail collapse (mobile always shows the full temporary drawer).
  const [collapsed, setCollapsed] = useState(() => readPref(prefKeys.sidebarCollapsed) === "1");
  const toggleCollapsed = () =>
    setCollapsed((c) => {
      const next = !c;
      writePref(prefKeys.sidebarCollapsed, next ? "1" : "0");
      return next;
    });
  const drawerWidth = collapsed ? DRAWER_WIDTH_COLLAPSED : DRAWER_WIDTH;
  // On a phone the search is an icon that opens across the whole bar (Specs/MobileLayout.md D5).
  const isPhone = useIsPhone();
  const [phoneSearch, setPhoneSearch] = useState(false);
  // The top bar, and the spacers that clear it, are a phone's height on a phone either way up.
  // The dense toolbar carries no heights of its own to override; a desktop keeps MUI's regular one.
  const toolbarVariant = isPhone ? "dense" : "regular";
  const phoneToolbar = isPhone
    ? { minHeight: PHONE_TOP_BAR.upright, [ON_ITS_SIDE]: { minHeight: PHONE_TOP_BAR.onItsSide } }
    : {};

  return (
    <Box sx={{ display: "flex", minHeight: "100vh", bgcolor: "background.default" }}>
      {/* Persistent top bar: navigation trigger (mobile), brand, quick search, account menu. */}
      {/* The safe-area insets are zero everywhere but an installed app on a phone with a notch or
          a home indicator (viewport-fit=cover in index.html), so a desktop renders as before. */}
      <AppBar
        position="fixed"
        sx={{
          zIndex: (t) => t.zIndex.drawer + 1,
          pt: "env(safe-area-inset-top)",
          pl: "env(safe-area-inset-left)",
          pr: "env(safe-area-inset-right)",
        }}
      >
        <Toolbar variant={toolbarVariant} sx={{ gap: 1, ...phoneToolbar }}>
          {isPhone && phoneSearch ? (
            <PhoneSearchBar onClose={() => setPhoneSearch(false)} />
          ) : (
            <>
              <IconButton
                color="inherit"
                edge="start"
                onClick={() => setMobileOpen(true)}
                aria-label={t("shell.openNavigation")}
                sx={{ display: { md: "none" } }}
              >
                <MenuIcon />
              </IconButton>
              {/* Other apps this deployment is wired to. Renders nothing until a system
                  administrator has configured some. */}
              <PartnerAppsMenu />
              <Stack
                direction="row"
                spacing={1}
                component={RouterLink}
                to="/"
                sx={{
                  alignItems: "center",
                  color: "inherit",
                  textDecoration: "none",
                  flexShrink: 0,
                  mr: 1
                }}>
                <ViewKanbanIcon />
                <Typography
                  variant="h6"
                  sx={{
                    fontWeight: 600,
                    display: { xs: "none", sm: "block" }
                  }}>
                  {t("common.productName")}
                </Typography>
              </Stack>
              <Box sx={{ flexGrow: 1 }} />
              {isPhone ? (
                <IconButton color="inherit" aria-label={t("shell.search.open")} onClick={() => setPhoneSearch(true)}>
                  <SearchIcon />
                </IconButton>
              ) : (
                <>
                  <QuickSearch />
                  <Tooltip title={t("shell.advancedSearch")}>
                    <IconButton color="inherit" component={RouterLink} to="/search" aria-label={t("shell.advancedSearch")}>
                      <ManageSearchIcon />
                    </IconButton>
                  </Tooltip>
                </>
              )}
              {/* On a phone the search icon joins the buttons on the right rather than sitting
                  centred between two spacers. */}
              {!isPhone && <Box sx={{ flexGrow: 1 }} />}
              <SystemSettingsButton />
              <UserMenu />
            </>
          )}
        </Toolbar>
        {/* Directly below the navigation bar and spanning the full width, because it is
            inside the bar rather than beside the content. */}
        <BannerStrip onHeightChange={setBannerHeight} />
      </AppBar>

      <Box component="nav" sx={{ width: { md: drawerWidth }, flexShrink: { md: 0 } }}>
        <Drawer
          variant="temporary"
          open={mobileOpen}
          onClose={() => setMobileOpen(false)}
          ModalProps={{ keepMounted: true }}
          sx={{
            display: { xs: "block", md: "none" },
            "& .MuiDrawer-paper": { width: DRAWER_WIDTH, pt: "env(safe-area-inset-top)", pl: "env(safe-area-inset-left)" },
          }}
        >
          {/* Mobile drawer is never the icon rail - full labels always. */}
          <SidebarContent collapsed={false} onNavigate={() => setMobileOpen(false)} />
        </Drawer>
        <Drawer
          variant="permanent"
          open
          sx={{
            display: { xs: "none", md: "block" },
            "& .MuiDrawer-paper": {
              width: drawerWidth,
              boxSizing: "border-box",
              borderRight: 1,
              borderColor: "divider",
              overflowX: "hidden",
              transition: (t) => t.transitions.create("width", { duration: t.transitions.duration.shorter }),
            },
          }}
        >
          {/* Spacer so the sidebar starts below the fixed top bar and its banners. */}
          <Toolbar variant={toolbarVariant} sx={phoneToolbar} />
          <Box sx={{ height: `calc(${bannerHeight}px + env(safe-area-inset-top))` }} />
          <SidebarContent collapsed={collapsed} onToggleCollapsed={toggleCollapsed} onNavigate={() => {}} />
        </Drawer>
      </Box>

      <Box
        component="main"
        sx={{
          flexGrow: 1,
          // Tighter on a phone (Specs/MobileLayout.md D7), where 24px a side is 13% of the width
          // upright, and 24px above and below is a tenth of the height on its side.
          p: isPhone ? 1.5 : 3,
          pl: `calc(${isPhone ? 12 : 24}px + env(safe-area-inset-left))`,
          pr: `calc(${isPhone ? 12 : 24}px + env(safe-area-inset-right))`,
          width: { md: `calc(100% - ${drawerWidth}px)` },
          // A flex item grows to its widest content unless something caps it. The width above caps
          // it on a desktop, so a board scrolls inside its own box there. A phone has no width
          // here, so without this the board widened the page, and the browser's layout viewport
          // with it, and a full-screen dialog came out as wide as the board.
          minWidth: isPhone ? 0 : "auto",
          transition: (t) => t.transitions.create("width", { duration: t.transitions.duration.shorter }),
        }}
      >
        {/* Spacer so content clears the fixed top bar and its banners. */}
        <Toolbar variant={toolbarVariant} sx={phoneToolbar} />
        <Box sx={{ height: `calc(${bannerHeight}px + env(safe-area-inset-top))` }} />
        <ProjectRoute>{children}</ProjectRoute>
        {/* Phones only; renders nothing on a desktop. */}
        <CaptureButton />
      </Box>
    </Box>
  );
}

/**
 * A project page whose project the API will not give. Each project page waits for its project
 * before it draws anything, so without this one would say "Loading" for good. The query is the one
 * the page itself makes, so this adds no request.
 *
 * Only a 403 or a 404 means the project is not there for this user. Any other failure says what
 * the server said, with a way to ask again: it once all read "it may not exist", which told a
 * person the rate limiter had refused that a project they had just been using might be gone.
 */
function ProjectRoute({ children }: { children: ReactNode }) {
  const location = useLocation();
  const { t } = useTranslation();
  const match = location.pathname.match(/^\/projects\/(\d+)/);
  const projectId = match ? Number(match[1]) : 0;
  const { error, isError, refetch } = useGetProjectQuery(projectId, { skip: !projectId });
  if (projectId && isError) {
    const status = (error as { status?: unknown } | undefined)?.status;
    if (status === 403 || status === 404) {
      return <Alert severity="warning">{t("projects.unavailable")}</Alert>;
    }
    return (
      <Alert
        severity="error"
        action={
          <Button color="inherit" size="small" onClick={() => void refetch()}>
            {t("common.tryAgain")}
          </Button>
        }
      >
        {apiErrorMessage(error, t("projects.loadFailed"))}
      </Alert>
    );
  }
  return <>{children}</>;
}

/** A single sidebar nav row that collapses to an icon (with a tooltip) on the icon rail. */
function NavRow({
  icon,
  label,
  to,
  onClick,
  selected,
  collapsed,
  indent,
  onNavigate,
}: {
  icon: ReactNode;
  label: string;
  to?: string;
  onClick?: () => void;
  selected?: boolean;
  collapsed: boolean;
  indent?: boolean;
  onNavigate: () => void;
}) {
  const sx = {
    minHeight: 44,
    justifyContent: collapsed ? "center" : "flex-start",
    px: collapsed ? 0 : indent ? 3 : 2,
  } as const;
  const handle = () => {
    onClick?.();
    onNavigate();
  };
  const inner = (
    <>
      <ListItemIcon sx={{ minWidth: 0, mr: collapsed ? 0 : 2, justifyContent: "center" }}>{icon}</ListItemIcon>
      {!collapsed && (
        <ListItemText primary={label} slotProps={{ primary: { variant: indent ? "body2" : "body1" } }} />
      )}
    </>
  );
  const button = to ? (
    <ListItemButton component={RouterLink} to={to} selected={selected} onClick={handle} sx={sx}>
      {inner}
    </ListItemButton>
  ) : (
    <ListItemButton selected={selected} onClick={handle} sx={sx}>
      {inner}
    </ListItemButton>
  );
  return (
    <ListItem disablePadding sx={{ display: "block" }}>
      {collapsed ? (
        <Tooltip title={label} placement="right">
          {button}
        </Tooltip>
      ) : (
        button
      )}
    </ListItem>
  );
}

/** Instance administration, to the right of the account menu - realm admins only (the
 * server enforces it too). Phones do not get system settings (Specs/MobileLayout.md D12). */
function SystemSettingsButton() {
  const { t } = useTranslation();  const { data: me } = useGetMeQuery();
  const location = useLocation();
  const isPhone = useIsPhone();
  if (!me?.isSystemAdmin || isPhone) return null;
  return (
    <Tooltip title={t("shell.systemSettings")}>
      <IconButton
        color="inherit"
        component={RouterLink}
        to="/system"
        aria-label={t("shell.systemSettings")}
        sx={{ opacity: location.pathname === "/system" ? 1 : 0.85 }}
      >
        <AdminPanelSettingsIcon />
      </IconButton>
    </Tooltip>
  );
}

/** Top-right account menu: profile & settings, theme, log out. */
function UserMenu() {
  const { t } = useTranslation();  const { data: me } = useGetMeQuery();
  const { mode: themeMode, toggle: toggleTheme } = useThemeMode();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const displayName = me ? `${me.firstName ?? ""} ${me.lastName ?? ""}`.trim() || me.username : "";

  return (
    <>
      <Tooltip title={displayName || t("shell.account.fallbackName")}>
        <IconButton size="small" onClick={(e) => setAnchor(e.currentTarget)} aria-label={t("shell.account.menu")}>
          <UserAvatar name={displayName} imageUrl={me?.profileImageUrl} size={32} tooltip={false} />
        </IconButton>
      </Tooltip>
      <Menu
        anchorEl={anchor}
        open={anchor != null}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "right" }}
        transformOrigin={{ vertical: "top", horizontal: "right" }}
      >
        <Box sx={{ px: 2, py: 1 }}>
          <Typography variant="subtitle2">{displayName}</Typography>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {me?.email}
          </Typography>
        </Box>
        <Divider />
        <MenuItem component={RouterLink} to="/profile" onClick={() => setAnchor(null)}>
          <ListItemIcon>
            <SettingsIcon fontSize="small" />
          </ListItemIcon>
          {t("shell.account.profile")}
        </MenuItem>
        <MenuItem onClick={toggleTheme}>
          <ListItemIcon>
            {themeMode === "dark" ? <LightModeIcon fontSize="small" /> : <DarkModeIcon fontSize="small" />}
          </ListItemIcon>
          {themeMode === "dark" ? t("shell.account.lightMode") : t("shell.account.darkMode")}
        </MenuItem>
        <Divider />
        <MenuItem onClick={logout}>
          <ListItemIcon>
            <LogoutIcon fontSize="small" />
          </ListItemIcon>
          {t("shell.account.logOut")}
        </MenuItem>
      </Menu>
    </>
  );
}

function SidebarContent({
  collapsed,
  onToggleCollapsed,
  onNavigate,
}: {
  collapsed: boolean;
  onToggleCollapsed?: () => void;
  onNavigate: () => void;
}) {
  const location = useLocation();
  const { t } = useTranslation();
  const { data: projects = [] } = useGetProjectsQuery();

  // Falls back to an assigned project when the route doesn't name one; public projects are
  // reachable from the dashboard's project list.
  const assigned = projects.filter((p) => p.myRole != null);

  // Resolve the project context from the route: every project page, its board included, sits
  // under /projects/:id.
  const projectMatch = location.pathname.match(/^\/projects\/(\d+)/);
  const routeProjectId = projectMatch ? Number(projectMatch[1]) : 0;

  // The selected project stays selected: the routed one wins, else the last one visited,
  // else the first assigned. It only changes when the user opens another from the Projects
  // page (no in-sidebar switcher anymore).
  const [lastId, setLastId] = useState<number>(() => Number(readPref(LAST_PROJECT_KEY) ?? 0));
  useEffect(() => {
    if (routeProjectId) writePref(LAST_PROJECT_KEY, String(routeProjectId));
  }, [routeProjectId]);
  useAdjustOnChange([routeProjectId], () => {
    if (routeProjectId) setLastId(routeProjectId);
  });

  const currentId =
    routeProjectId ||
    (projects.some((p) => p.id === lastId) ? lastId : 0) ||
    assigned[0]?.id ||
    0;
  const current = projects.find((p) => p.id === currentId) ?? null;

  // Projects live on the dashboard now, and System sits in the top bar beside the account
  // menu - so this is just the one entry.
  const items = [
    { label: t("shell.nav.dashboard"), icon: <SpaceDashboardIcon />, to: "/", selected: location.pathname === "/" },
  ];

  return (
    <Box sx={{ display: "flex", flexDirection: "column", height: "100%" }}>
      <Box sx={{ flexGrow: 1, overflowY: "auto", overflowX: "hidden" }}>
        <List>
          {items.map((item) => (
            <NavRow key={item.to} {...item} collapsed={collapsed} onNavigate={onNavigate} />
          ))}
        </List>

        {current && (
          <>
            <Divider />
            <List
              dense
              disablePadding
              subheader={
                collapsed ? undefined : (
                  <ListSubheader component="div" sx={{ lineHeight: "32px" }}>
                    {t("shell.nav.project")}
                  </ListSubheader>
                )
              }
            >
              {/* The selected project - a static label now, not a switcher. */}
              {!collapsed && (
                <Box sx={{ px: 2, pb: 1, minWidth: 0 }}>
                  <Typography variant="subtitle2" noWrap>
                    {current.name}
                  </Typography>
                  <Typography variant="caption" noWrap sx={{
                    color: "text.secondary"
                  }}>
                    {current.key}
                    {current.myRole == null ? ` · ${t("shell.nav.readOnly")}` : ""}
                  </Typography>
                </Box>
              )}
              <ProjectNav project={current} pathname={location.pathname} collapsed={collapsed} onNavigate={onNavigate} />
            </List>
          </>
        )}
      </Box>

      {/* Desktop-only collapse toggle (mobile never passes onToggleCollapsed). */}
      {onToggleCollapsed && (
        <>
          <Divider />
          <List>
            <NavRow
              icon={collapsed ? <ChevronRightIcon /> : <ChevronLeftIcon />}
              label={collapsed ? t("shell.nav.expand") : t("shell.nav.collapse")}
              onClick={onToggleCollapsed}
              collapsed={collapsed}
              onNavigate={() => {}}
            />
          </List>
        </>
      )}
    </Box>
  );
}

/** Navigation for the sidebar's current project, filtered by the project type's feature set. */
/** A row of the project menu, which a phone leaves off when it is desk work. */
type NavEntry = { order: number; label: string; icon: ReactNode; to: string; selected: boolean } & PhoneHideable;

function ProjectNav({
  project,
  pathname,
  collapsed,
  onNavigate,
}: {
  project: ProjectDto;
  pathname: string;
  collapsed: boolean;
  onNavigate: () => void;
}) {
  const isProgram = project.type === ProjectType.Program;
  const { t } = useTranslation();  const { data: boards = [] } = useGetBoardsByProjectQuery(project.id, { skip: isProgram });
  // The project-level board (sprint boards also appear in this list).
  const primaryBoard = projectBoard(boards);
  const features = projectFeatures(project);
  // The container levels the project's types use: with none, no Containers entry
  // (Specs/PlanningLayouts.md, "One page for every level").
  const { levels } = useProjectLevels(project.id);
  const base = `/projects/${project.id}`;
  const onBoardOfProject = pathname === projectBoardPath(project.id);
  const isAdmin = project.myRole === ProjectRole.Admin;
  // The timelines, dependencies, the archive and settings are desk work, left off a phone's menu
  // (Specs/MobileLayout.md D12); their routes show a phone a note instead.
  const isPhone = useIsPhone();
  // Settings is its own admin-only nav row.
  const settingsItem = isAdmin
    ? [{ order: 130, label: t("shell.nav.settings"), icon: <SettingsIcon fontSize="small" />, to: `${base}/settings`, selected: pathname === `${base}/settings`, hideOnPhone: true }]
    : [];

  const render = (item: NavEntry) => (
    <NavRow key={item.to} {...item} indent collapsed={collapsed} onNavigate={onNavigate} />
  );

  // Programs are planning/visibility only: Timeline, Dashboard, Reports, Team.
  if (isProgram) {
    const programItems: NavEntry[] = [
      { order: 10, label: t("shell.nav.timeline"), icon: <ViewTimelineIcon fontSize="small" />, to: `${base}/timeline`, selected: pathname === `${base}/timeline`, hideOnPhone: true },
      { order: 20, label: t("shell.nav.dashboard"), icon: <SpaceDashboardIcon fontSize="small" />, to: `${base}/dashboard`, selected: pathname === `${base}/dashboard` },
      { order: 30, label: t("shell.nav.reports"), icon: <BarChartIcon fontSize="small" />, to: `${base}/reports`, selected: pathname === `${base}/reports` },
      { order: 40, label: t("shell.nav.team"), icon: <GroupsIcon fontSize="small" />, to: `${base}/team`, selected: pathname === `${base}/team` },
      ...settingsItem,
    ];
    return <>{shownOn(programItems, isPhone).map(render)}</>;
  }

  // Ordered most-used first (orders 10..120 leave room for plugin items to slot between).
  // Feature-gated entries drop out when the feature is off. Plugin-contributed items
  // (e.g. the pipelines plugin's "Pipelines") are merged in by their declared order.
  const coreItems = [
    ...(primaryBoard
      ? [{ order: 10, label: t("shell.nav.board"), icon: <ViewKanbanIcon fontSize="small" />, to: projectBoardPath(project.id), selected: onBoardOfProject }]
      : []),
    { order: 20, label: t("shell.nav.planning"), icon: <ListAltIcon fontSize="small" />, to: base, selected: pathname === base },
    ...(features.sprints
      ? [{ order: 30, label: t("shell.nav.sprints"), icon: <DirectionsRunIcon fontSize="small" />, to: `${base}/sprints`, selected: pathname === `${base}/sprints` }]
      : []),
    // One entry for every level of container, whatever the project's levels are called. It stays
    // marked on a container's page and on a level's "No {level}".
    ...(features.epics && levels.length > 0
      ? [
          {
            order: 40,
            label: t("shell.nav.containers"),
            icon: <AccountTreeIcon fontSize="small" />,
            to: `${base}/containers`,
            selected: pathname.startsWith(`${base}/containers`) || pathname.startsWith(`${base}/levels/`),
          },
        ]
      : []),
    ...(features.dependencies
      ? [{ order: 45, label: t("shell.nav.dependencies"), icon: <HubIcon fontSize="small" />, to: `${base}/dependencies`, selected: pathname === `${base}/dependencies`, hideOnPhone: !DEPENDENCY_GRAPH_ON_PHONES }]
      : []),
    ...(features.gantt
      ? [{ order: 50, label: t("shell.nav.timeline"), icon: <ViewTimelineIcon fontSize="small" />, to: `${base}/gantt`, selected: pathname === `${base}/gantt`, hideOnPhone: true }]
      : []),
    { order: 60, label: t("shell.nav.requirements"), icon: <FactCheckIcon fontSize="small" />, to: `${base}/requirements`, selected: pathname === `${base}/requirements` },
    ...(features.reports
      ? [{ order: 70, label: t("shell.nav.reports"), icon: <BarChartIcon fontSize="small" />, to: `${base}/reports`, selected: pathname === `${base}/reports` }]
      : []),
    ...(features.testPlans
      ? [{ order: 90, label: t("shell.nav.testPlans"), icon: <ChecklistIcon fontSize="small" />, to: `${base}/testplans`, selected: pathname === `${base}/testplans` }]
      : []),
    // Archive is NOT gated on sprints: deleted work exists in every project, and the settings
    // page promises it is recoverable from here.
    { order: 110, label: t("shell.nav.archive"), icon: <InventoryIcon fontSize="small" />, to: `${base}/archive`, selected: pathname === `${base}/archive`, hideOnPhone: true },
    { order: 120, label: t("shell.nav.team"), icon: <GroupsIcon fontSize="small" />, to: `${base}/team`, selected: pathname === `${base}/team` },
    ...settingsItem,
  ];
  const subItems: NavEntry[] = [
    ...coreItems,
    ...pluginNavItems
      .filter((item) => item.isVisible?.(project) ?? true)
      .map((item) => ({
        order: item.order,
        label: labelOf(item.label),
        icon: item.icon,
        to: `${base}${item.path}`,
        selected: pathname === `${base}${item.path}`,
        hideOnPhone: item.hideOnPhone,
      })),
  ].sort((a, b) => a.order - b.order);

  return <>{shownOn(subItems, isPhone).map(render)}</>;
}
