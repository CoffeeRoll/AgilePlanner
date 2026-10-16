/**
 * People, their profiles, their permissions and their project membership.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */
import { ProjectRole } from "./projects";

export interface ProjectMemberDto {
  projectId: number;
  userId: string;
  username: string;
  email: string;
  displayName: string;
  profileImageUrl?: string | null;
  role: ProjectRole;
}

export interface UserDto {
  id: string;
  identityProviderId: string;
  username: string;
  email: string;
  firstName?: string | null;
  lastName?: string | null;
  profileImageUrl?: string | null;
  /** True when the caller holds the Keycloak realm role "admin" (only meaningful on /users/me). */
  isSystemAdmin?: boolean;
  /** Creator permissions (assigned on the System page; system admins hold both implicitly). */
  isProjectCreator?: boolean;
  isProgramCreator?: boolean;
  assignedProjectIds: number[];
}

export interface SetUserPermissionsDto {
  isProjectCreator: boolean;
  isProgramCreator: boolean;
}

export interface AddProjectMemberDto {
  userId: string;
  role: ProjectRole;
}

export interface UpdateProfileDto {
  firstName?: string | null;
  lastName?: string | null;
  profileImageUrl?: string | null;
}

/** The signed-in user's own preferences (users/me/preferences). */
export interface UserPreferencesDto {
  /** The locale they chose, or null when they never chose and the browser decides. */
  locale: string | null;
  /** Every locale this deployment can render, as the server spells them. */
  supportedLocales: string[];
}

/** Replaces the whole set, so a field left null is cleared. */
export interface UpdateUserPreferencesDto {
  locale: string | null;
}
