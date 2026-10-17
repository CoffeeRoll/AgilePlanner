import { i18n } from "./i18n";

/** Presentation for a linked CI job's status. The status string comes from the CI provider (for
 * Jenkins: a build result or ball color), so we normalize the common values and fall back to
 * showing an unknown one verbatim. */
type ChipColor = "default" | "success" | "error" | "warning" | "info";

export function ciStatusInfo(status: string): { label: string; color: ChipColor } {
  switch (status.toLowerCase()) {
    case "success":
      return { label: i18n.t("plugins.ci.success"), color: "success" };
    case "failed":
    case "failure":
      return { label: i18n.t("plugins.ci.failed"), color: "error" };
    case "unstable":
      return { label: i18n.t("plugins.ci.unstable"), color: "warning" };
    case "building":
      return { label: i18n.t("plugins.ci.building"), color: "info" };
    case "aborted":
      return { label: i18n.t("plugins.ci.aborted"), color: "default" };
    case "disabled":
      return { label: i18n.t("plugins.ci.disabled"), color: "default" };
    case "not built":
    case "not_built":
      return { label: i18n.t("plugins.ci.notBuilt"), color: "default" };
    default:
      return { label: status.charAt(0).toUpperCase() + status.slice(1), color: "default" };
  }
}

export const isCiPass = (s?: string | null) => s?.toLowerCase() === "success";
export const isCiFail = (s?: string | null) => {
  const l = s?.toLowerCase();
  return l === "failed" || l === "failure";
};
export const isCiBuilding = (s?: string | null) => s?.toLowerCase() === "building";
