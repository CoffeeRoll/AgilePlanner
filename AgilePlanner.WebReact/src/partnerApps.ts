/**
 * Partner-apps editing decisions, kept out of the component so they can be tested (AP-25).
 */
import type { PartnerAppDto, SavePartnerAppDto } from "./types";

/**
 * Whether the draft differs from what the server holds.
 *
 * Drives the save button, so both ways of being wrong cost something real: reporting no change
 * when there is one leaves an administrator unable to save, and reporting a change when there is
 * none makes the button never settle and invites a pointless write.
 *
 * A provider entry's url is deliberately NOT compared. It is resolved server-side, so the draft
 * holds null where the stored copy holds a resolved address, and comparing them would report a
 * change nobody made - permanently.
 */
export function hasUnsavedChanges(draft: SavePartnerAppDto[], stored: PartnerAppDto[]): boolean {
  if (draft.length !== stored.length) {
    return true;
  }
  return !draft.every((d, i) => {
    const s = stored[i];
    const sameSource = (d.provider ?? null) === (s.provider ?? null);
    const sameUrl = d.provider ? true : (d.url ?? "") === (s.url ?? "");
    return d.label === s.label && d.enabled === s.enabled && sameSource && sameUrl;
  });
}

/**
 * The editable draft for what the server returned.
 *
 * A provider entry's url is dropped rather than carried: it belongs to the deployment, and keeping
 * the resolved value in the draft would send it back on the next save, where the server refuses an
 * entry that has both a provider and an address.
 */
export function toDraft(stored: PartnerAppDto[]): SavePartnerAppDto[] {
  return stored.map((a) => ({
    label: a.label,
    url: a.provider ? null : (a.url ?? ""),
    provider: a.provider ?? null,
    enabled: a.enabled,
  }));
}
