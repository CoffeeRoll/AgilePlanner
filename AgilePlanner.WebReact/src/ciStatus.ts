/** Presentation for a linked CI job's status. The status string comes from the CI provider (for
 * Jenkins: a build result or ball color), so we normalize the common values and fall back to
 * showing an unknown one verbatim. */
type ChipColor = "default" | "success" | "error" | "warning" | "info";

export function ciStatusInfo(status: string): { label: string; color: ChipColor } {
  switch (status.toLowerCase()) {
    case "success":
      return { label: "Success", color: "success" };
    case "failed":
    case "failure":
      return { label: "Failed", color: "error" };
    case "unstable":
      return { label: "Unstable", color: "warning" };
    case "building":
      return { label: "Building", color: "info" };
    case "aborted":
      return { label: "Aborted", color: "default" };
    case "disabled":
      return { label: "Disabled", color: "default" };
    case "not built":
    case "not_built":
      return { label: "Not built", color: "default" };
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
