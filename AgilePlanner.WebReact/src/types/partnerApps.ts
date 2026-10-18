/**
 * The partner-apps menu: the waffle beside the product name (AP-25).
 */

import type { MessageDto } from "./messages";

/**
 * One entry in the menu.
 *
 * An entry points at an app in one of two ways and never both: a `url` somebody typed, or a
 * `provider` the deployment configures, whose address is resolved server-side at read time. The
 * second means a companion's link follows the deployment instead of recording a snapshot of it.
 */
export interface PartnerAppDto {
  label: string;
  /** Where it goes. Null for a provider the deployment no longer configures. */
  url?: string | null;
  /** The deployment provider this entry follows, or null for a typed address. */
  provider?: string | null;
  enabled: boolean;
  /** Whether it currently has somewhere to go. Readers only ever receive resolved entries. */
  resolved: boolean;
  /** Why it cannot be shown, for the administration list. */
  detail?: string | null;
  /** The same, coded, which is what the client shows (apiMessageText). */
  detailCoded?: MessageDto | null;
}

/** The write shape. `url` and `provider` are alternatives; exactly one is required. */
export interface SavePartnerAppDto {
  label: string;
  url?: string | null;
  provider?: string | null;
  enabled: boolean;
}

/** What the administration page needs: the entries, and what the deployment offers. */
export interface PartnerAppsAdminDto {
  apps: PartnerAppDto[];
  /** Provider keys this deployment configures an address for. */
  availableProviders: string[];
}
