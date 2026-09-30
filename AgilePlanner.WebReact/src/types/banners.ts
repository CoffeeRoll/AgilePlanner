/**
 * System banners: the strip of notices below the navigation bar (AP-24).
 */

/**
 * One run of text within a banner.
 *
 * Structured rather than markup, which is what lets a banner carry several colours and links
 * without a parser or a sanitiser standing between an administrator and every user's browser.
 * The server validates each field on its own; see BannerService.Normalize.
 */
export interface BannerSegmentDto {
  text: string;
  /** Hex, #rgb or #rrggbb. Absent inherits the strip's foreground. */
  color?: string | null;
  /** http(s), or a path within the app beginning "/". Absent renders as plain text. */
  href?: string | null;
  bold?: boolean;
}

export interface BannerDto {
  id: number;
  /** The project this belongs to, or null for an instance-wide banner. */
  projectId?: number | null;
  /** The project's short key, for the marker. Null on an instance-wide banner. */
  projectKey?: string | null;
  segments: BannerSegmentDto[];
  /** Hex background for the whole strip. Absent uses the theme default. */
  backgroundColor?: string | null;
  isActive: boolean;
  /**
   * Whether a reader may hide this for themselves. False by default, because a dismissal is
   * permanent for that user and a critical notice should not be hideable by reflex.
   */
  isDismissible: boolean;
  sortOrder: number;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

/**
 * The write shape. Server-assigned fields are absent on purpose.
 *
 * No `sortOrder`: position is owned by the drag-and-drop ordering and changed only by reordering.
 * If saving carried a position, editing a banner would move it every time.
 */
export interface SaveBannerDto {
  segments: BannerSegmentDto[];
  backgroundColor?: string | null;
  isActive: boolean;
  isDismissible: boolean;
}
