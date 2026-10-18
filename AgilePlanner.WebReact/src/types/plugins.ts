/**
 * The plugin catalog, installation and per-project settings.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

import type { MessageDto } from "./messages";

/** A configured plugin catalog, and whether it could be read. */
export interface PluginCatalogSourceDto {
  url: string;
  name?: string | null;
  publisher?: string | null;
  read: boolean;
  /** Set by the deployment rather than added here, so it cannot be removed from this page. */
  locked: boolean;
  /** Why not. Shown so an administrator can fix it rather than guess. */
  error?: string | null;
}

/** One version of an available plugin, as the install confirmation must describe it. */
export interface PluginVersionDto {
  version: string;
  sdk: string;
  /** Decided by the server, which knows its own SDK version. Never re-derived here. */
  compatible: boolean;
  incompatibleReason?: string | null;
  /** The same, coded, which is what the client shows (apiMessageText). */
  incompatibleReasonCoded?: MessageDto | null;
  license?: string | null;
  licenseUrl?: string | null;
  hasFrontend: boolean;
  ownsTables: boolean;
  deprecated: boolean;
  requiredCapabilities: string[];
  optionalCapabilities: string[];
  requiresSystemActor: boolean;
  capabilityRationale?: string | null;
}

/** A plugin a catalog offers, merged with what is installed. */
export interface AvailablePluginDto {
  id: string;
  name: string;
  summary: string;
  source?: string | null;
  catalogName: string;
  publisher?: string | null;
  installed: boolean;
  installedVersion?: string | null;
  updateAvailable: boolean;
  /** What an install defaults to - the newest USABLE version, not the newest. */
  latestCompatibleVersion?: string | null;
  /** Every version, newest first, including incompatible ones. */
  versions: PluginVersionDto[];
}

export interface AvailablePluginsDto {
  sources: PluginCatalogSourceDto[];
  plugins: AvailablePluginDto[];
  /** Installed but not loaded: awaiting a restart, or failing to load. */
  pendingRestart: string[];
  /** Whether this deployment supervises the API, and so whether restarting from here works. */
  canRestart: boolean;
}

/** One configurable field of a plugin, with its declaration and current effective value. */
export interface PluginSettingFieldDto {
  key: string;
  label: string;
  kind: "Text" | "Secret" | "Url" | "Number" | "Bool" | "Select";
  scope: "System" | "Project";
  required: boolean;
  help?: string | null;
  options: string[];
  /** Null for secrets, always - their value never leaves the server. */
  value: string | null;
  /** Whether anything supplies a value. The only signal a client gets about a secret. */
  hasValue: boolean;
  /** "Unset" | "Default" | "Configuration" | "System" | "Project" - where the value came from. */
  source: string;
  /** Whether a stored row exists at THIS scope, and so whether Reset does anything. */
  isOverridden: boolean;
}

export interface PluginSettingsDto {
  pluginName: string;
  /** The plugin's package id, which names the namespace its labels' translations are in. */
  package: string;
  fields: PluginSettingFieldDto[];
}

export interface PluginStateDto {
  name: string;
  assemblyName: string;
  enabled: boolean;
  /** Version of the assembly currently LOADED, or null when it carries none. After an update this
   * is the running one, which differs from the catalog's until the API restarts. */
  version?: string | null;
  providerKeys: string[];
  /** Core-data capabilities the plugin says it cannot work without. */
  requiredCapabilities: string[];
  /** Capabilities it uses when available and degrades without. */
  optionalCapabilities: string[];
  /** Whether it asks to act with no user present. Declaring this grants nothing - each
   * project opts in separately. */
  requiresSystemActor: boolean;
  /** Why the plugin says it needs these, shown at approval time. */
  capabilityRationale?: string | null;
  /** Capabilities the plugin can currently use - approved by an admin, or from installing it. */
  grantedCapabilities: string[];
  /** True when nobody has reviewed this plugin yet, so what it holds came from being installed
   * rather than from a decision. Approving or revoking once clears it. */
  autoGranted: boolean;
  /** Requested capabilities that are never granted on install and always need an explicit yes. */
  capabilitiesNeedingApproval: string[];
  /** True when the request grew since it was last approved. What it already had keeps working;
   * the new request is denied until approved. */
  needsReapproval: boolean;
}
