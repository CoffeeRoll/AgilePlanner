import StyleIcon from "@mui/icons-material/Style";
import type { FrontendPlugin } from "@agileplanner/plugin-sdk";

/**
 * Must match the backend plugin's `IAgilePlannerPlugin.Name`
 * (`PlanningPokerPlugin.PluginName`) — it is the key the per-project plugin switch stores in
 * `Project.DisabledPlugins`, which replaced the old core `EnablePoker` feature flag.
 */
export const PLANNING_POKER_PLUGIN = "Planning poker";

/**
 * The planning-poker feature's frontend plugin: it owns the "Poker" project-nav entry (and the
 * route it points at), contributed through the navItems slot rather than hardcoded in the app
 * shell. Visibility follows the project's plugin switch — turning "Planning poker" off for a
 * project hides the menu item, and the backend refuses its endpoints for the same reason.
 */
const planningPokerPlugin: FrontendPlugin = {
  key: "planningpoker",
  navItems: [
    {
      label: "Poker",
      icon: <StyleIcon fontSize="small" />,
      path: "/poker",
      // Where Poker has always sat: between Reports (70) and Test plans (90).
      order: 80,
      isVisible: (project) =>
        !(project.disabledPlugins ?? []).some(
          (name) => name.trim().toLowerCase() === PLANNING_POKER_PLUGIN.toLowerCase(),
        ),
    },
  ],
};

export default planningPokerPlugin;
