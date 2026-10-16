/**
 * What to tell someone about the name and key they are typing (Specs-free: this is UI wording, but
 * the rules behind it are the server's - see ApiService ProjectKeys).
 *
 * Shared by the create dialog and project settings so the two say the same thing about the same
 * situation. They ask different questions of it - one is naming something new, the other is
 * renaming something that exists and must not collide with itself - which is exactly the kind of
 * difference that goes wrong when the wording is written twice.
 */

import { i18n } from "./i18n";
import type { ProjectDto, ProjectKeyCheckDto } from "./types";
import { ProjectType } from "./types";

/**
 * "You already have one of these", or null.
 *
 * Names are NOT unique and this does not make them so: it is a warning, not a rule. Checked against
 * the projects the user can already SEE - a check across every project would answer questions about
 * ones they cannot open, and since duplicates are legal there would be nothing to enforce with the
 * answer anyway.
 */
export function duplicateNameNotice(
  name: string,
  projects: ProjectDto[],
  /** The project being renamed, which is not a duplicate of itself. */
  selfId?: number,
): string | null {
  const wanted = name.trim().toLowerCase();
  if (!wanted) return null;

  const clash = projects.find((p) => p.id !== selfId && p.name.trim().toLowerCase() === wanted);
  if (!clash) return null;

  // Two messages rather than one with the noun swapped in: "a project" and "a program" do not
  // decline the same way in every language.
  return clash.type === ProjectType.Program
    ? i18n.t("projects.identity.duplicateProgram", { name: clash.name })
    : i18n.t("projects.identity.duplicateProject", { name: clash.name });
}

/**
 * "That key is taken and here is what you will actually get", or null.
 *
 * Only when a key was TYPED. A key derived from the name is free by construction - the field is
 * simply showing what it resolved to - and warning that "AP" was taken while displaying "AP2"
 * would be a complaint about a decision nobody made.
 */
export function takenKeyNotice(check: ProjectKeyCheckDto | undefined, keyEdited: boolean): string | null {
  if (!check || !keyEdited || !check.requested || check.available) return null;
  return i18n.t("projects.identity.keyTaken", { key: check.key, suggested: check.suggested });
}

/**
 * What the create toast says, or null when there is nothing worth interrupting for.
 *
 * Only fires when the key that was ASKED for is not the key that was assigned. That can happen
 * after the dialog's own check passed - somebody else can take a key in the seconds a dialog sits
 * open - and it is the one outcome a person needs told after the fact rather than before it.
 */
export function assignedKeyNotice(requestedKey: string | null, assignedKey: string): string | null {
  const wanted = (requestedKey ?? "").trim().toUpperCase();
  if (!wanted || wanted === assignedKey.toUpperCase()) return null;
  return i18n.t("projects.identity.keyAssigned", { requested: wanted, assigned: assignedKey });
}
