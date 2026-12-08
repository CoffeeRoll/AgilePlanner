import { ProjectRole, type ProjectDto } from "./types";

/**
 * Whether the current user may change things in this project. Members and admins can;
 * Observers and non-member viewers of public projects (myRole == null) are read-only.
 */
export function canEditProject(project?: ProjectDto | null): boolean {
  return project?.myRole === ProjectRole.Admin || project?.myRole === ProjectRole.Member;
}

/**
 * Whether the current user administers this project: shapes its sprints and boards and manages its
 * members. The server's `IsAdminAsync` checks the same role, so a control shown on this answer is
 * one the server accepts.
 */
export function isProjectAdmin(project?: ProjectDto | null): boolean {
  return project?.myRole === ProjectRole.Admin;
}
