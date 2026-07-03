// Mirrors the AgilePlanner.Dtos contracts (ASP.NET serializes as camelCase).

export enum ProjectType {
  Kanban = 0,
  Scrum = 1,
  Waterfall = 2,
  IssueTracker = 3,
  Generic = 4,
}

export enum CardType {
  Task = 0,
  Bug = 1,
  Story = 2,
  Epic = 3,
  Feature = 4,
}

export enum ProjectRole {
  Member = 0,
  Admin = 1,
  /** Read-only access to assigned projects. */
  Observer = 2,
}

export enum SprintStatus {
  Planned = 0,
  Active = 1,
  Completed = 2,
}

export interface ProjectDto {
  id: number;
  name: string;
  description?: string | null;
  key: string;
  archiveDeletedCards?: boolean | null;
  effectiveArchiveDeletedCards: boolean;
  type: ProjectType;
  parentProjectId?: number | null;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  myRole?: ProjectRole | null;
}

export interface BoardDto {
  id: number;
  projectId: number;
  name: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface BoardColumnDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
}

export interface SwimlaneDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
}

export interface CardDto {
  id: number;
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  number: number;
  projectKey: string;
  epicId?: number | null;
  epicTitle?: string | null;
  epicColor?: string | null;
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  completedAt?: string | null;
  assignedUserId?: string | null;
  assignedUserName?: string | null;
  assignedUserImageUrl?: string | null;
  commentCount: number;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface CardLinkDto {
  id: number;
  linkTypeId: number;
  sourceCardId: number;
  sourceRef: string;
  sourceTitle: string;
  targetCardId: number;
  targetRef: string;
  targetTitle: string;
}

export interface CreateCardLinkDto {
  sourceCardId: number;
  targetCardId: number;
  linkTypeId: number;
}

export interface LinkTypeDto {
  id: number;
  forwardLabel: string;
  reverseLabel: string;
  isBuiltIn: boolean;
}

export interface CreateLinkTypeDto {
  forwardLabel: string;
  reverseLabel: string;
}

export interface SprintDto {
  id: number;
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  isActive: boolean;
  status: SprintStatus;
  committedPoints?: number | null;
  completedAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface CardCommentDto {
  id: number;
  cardId: number;
  body: string;
  authorName: string;
  createdAt: string;
}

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
  assignedProjectIds: number[];
}

// ---- request payloads ----
export interface CreateProjectDto {
  name: string;
  description?: string | null;
  key?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
}

export interface CreateBoardDto {
  projectId: number;
  name?: string | null;
}

export interface CreateBoardColumnDto {
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
}

export interface CreateSwimlaneDto {
  boardId: number;
  name: string;
  position: number;
}

export interface CreateCardDto {
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  storyPoints?: number | null;
  assignedUserId?: string | null;
}

export interface UpdateCardDto {
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  assignedUserId?: string | null;
  /** Reported-by/creator display name; null/omitted leaves it unchanged. */
  createdByName?: string | null;
}

export interface PokerVoterDto {
  userId: string;
  displayName: string;
  profileImageUrl?: string | null;
  /** Null while hidden (only revealed votes and your own vote carry a value). */
  points?: number | null;
}

export interface PokerStateDto {
  revealed: boolean;
  votes: PokerVoterDto[];
}

export interface UpdateProjectDto {
  name: string;
  description?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
  archiveDeletedCards?: boolean | null;
}

export interface UpdateSprintDto {
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  status: SprintStatus;
}

export interface MoveCardDto {
  columnId?: number | null;
  swimlaneId?: number | null;
  targetIndex: number;
}

export interface CreateSprintDto {
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
}

export interface CreateCommentDto {
  cardId: number;
  body: string;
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
