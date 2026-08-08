import RocketLaunchIcon from "@mui/icons-material/RocketLaunch";
import type { FrontendPluginFactory } from "@agileplanner/plugin-sdk";

/**
 * The pipelines feature's frontend plugin. It owns the "Pipelines" entry in the project
 * navigation (contributed via the navItems slot rather than hardcoded in the app shell) —
 * the reference example of a plugin adding a menu item.
 */
const pipelinesPlugin: FrontendPluginFactory = () => ({
  key: "pipeline",
  navItems: [
    {
      label: "Pipelines",
      icon: <RocketLaunchIcon fontSize="small" />,
      path: "/pipelines",
      // Between Test plans (90) and Archive (110) — where Pipelines sits in the menu order.
      order: 100,
    },
  ],
});

export default pipelinesPlugin;
