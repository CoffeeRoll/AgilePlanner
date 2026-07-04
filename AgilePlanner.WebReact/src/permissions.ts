import { ProjectRole, type ProjectDto } from "./types";

/**
 * Whether the current user may change things in this project. Members and admins can;
 * Observers and non-member viewers of public projects (myRole == null) are read-only.
 */
export function canEditProject(project?: ProjectDto | null): boolean {
  return project?.myRole === ProjectRole.Admin || project?.myRole === ProjectRole.Member;
}
