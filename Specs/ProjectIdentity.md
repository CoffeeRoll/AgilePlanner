# Project names and keys

> **Status:** Implemented - One consequence deferred; see the spec.

## Status

**Implemented**, except one consequence recorded under [Deferred](#deferred) - the re-titling of
reference-graph nodes runs inline, one save per node, which is fine at the sizes this sees today and
is not where it should end up.

| Piece | Where |
|---|---|
| Derivation and collision rules (pure) | `ApiService/Services/ProjectKeys.cs` |
| Availability, and applying a change | `ApiService/Services/ProjectService.cs` |
| The endpoint the dialogs ask | `ProjectController.CheckKey` (`GET projects/key-check`) |
| Wording, shared by both dialogs | `WebReact/src/projectIdentity.ts` |
| Where it is used | `CreateProjectDialog`, `ProjectSettingsPage` (General) |

## Why

Two things happened silently, and both were only discoverable after the fact:

- **Two projects could have the same name**, with nothing said. That is legal and occasionally
  deliberate; it is also the single most common way somebody creates a second project instead of
  finding the one they already had.
- **A taken key was renumbered without a word.** Asking for `AGP` when `AGP` existed produced a
  project called `AGP2` - *including when the key had been typed by hand*, which is the version that
  reads as a bug rather than a convenience.

Neither was wrong to do. Both were wrong to do quietly.

## What a name is, and what a key is

They are not the same kind of thing, and the difference decides everything below.

**A name is a label.** Nothing resolves it, nothing is unique about it, and two projects sharing one
breaks nothing.

**A key is an identifier, and it is not stored on anything it identifies.** A card ref is the
project's key and the card's number *rendered together* at read time - there is no `AGP-42` column
anywhere. That is why keys are globally unique, and why renaming one is nearly free: every ref in
the product re-renders itself. "Nearly" is the subject of [Renaming](#renaming-a-key).

## The rules

One implementation, in `ProjectKeys`, because it is now answered in two places - when a project is
created, and while a dialog is still open asking what key it will get. Two implementations would
drift, and the way they would drift is the worst kind: the dialog would promise a key the server
then quietly changed, which is the behaviour this exists to remove.

| Input | Key |
|---|---|
| A typed key | Letters and digits only, uppercased, capped at 6 |
| Two or more words | Their initials, up to four (`Agile Planner` -> `AP`) |
| One word | Its opening letters (`Checkout` -> `CHE`) |
| Nothing usable | `PRJ` |

A collision appends the first free number (`AGP` -> `AGP2` -> `AGP3`), compared case-insensitively
because keys are displayed uppercase everywhere and `agp` is the same key to anyone reading a ref.

**The collision rule is unchanged, on purpose.** It is a safety net for a race - two people creating
at once must not produce an error - and the fix for the original complaint was never to make it fail
but to say so first.

## What each check is allowed to see

The two questions have different answers, and the difference is a privacy one.

| | Checked against | Why |
|---|---|---|
| **Name** | Only the projects the caller can already see | A check across every project would answer questions about ones they cannot open. Duplicates are legal, so there is nothing to enforce with a wider answer anyway - the warning means "you already have one of these", which is about their own visible world |
| **Key** | Every project | Keys are globally unique; a check scoped to what they can see would call a taken key free and hand back a different one at create time - exactly the surprise being removed |

The key check is therefore a weak existence oracle: ask about `SEC`, learn that *something* uses it.
That is **not a new disclosure** - creating a project already revealed it by handing back a key that
was not the one requested - and the endpoint is gated to people who can act on the answer: someone
who may create a project or program, or the admin of the project being renamed.

## Feedback, and what it does not do

- **A duplicate name warns and does not block.** Names are not unique, existing ones may already
  collide, and turning that into a rule at create time is a different decision from telling somebody
  what they are about to do.
- **A taken key names its replacement**: "AGP is already taken - this will be saved as AGP2."
- **Only a TYPED key warns.** A key derived from a name is free by construction; the field is simply
  showing what it resolved to, and complaining that `AP` was taken while displaying `AP2` would be a
  warning about a decision nobody made.
- **The key field follows the name until it is typed in**, then stays. Emptying it hands control
  back. It is derived from the query result rather than stored, so the field never fights the user
  while a request is in flight, and an untouched field sends *no* key - the server derives it again
  at the moment of creation, so a suggestion that went stale cannot be written in.
- **A toast reports a key that changed anyway.** The dialog's check can be overtaken: somebody else
  can take a key in the seconds it sits open, and the server still de-dupes rather than failing. That
  is the one outcome that has to be reported after the fact rather than before it.

## Renaming a key

Renaming re-renders every ref in the product for free. Three things do not come with it:

| | What happens | Handled |
|---|---|---|
| Reference-graph node titles | A card node caches `AGP-42 - Login fails`, built when it was created | **Yes** - rebuilt through the card provider on rename |
| Old ref URLs (`/cards/AGP-42`) | Resolve by key + number, so they stop resolving | No - stated in the UI before saving |
| Refs written into text | Descriptions, comments, anything outside the product | No, and not plausibly fixable |

A fourth is worth knowing because it is silent: an **export file** carries `exportedFrom.projectKey`
and per-item refs, and replace-on-import matches on them (`Specs/ImportExport.md`). Re-importing a
file taken before a rename no longer recognises its own items, so it creates new ones instead of
offering to replace them. That is the additive default doing what it says, and it is the right
outcome - but it looks like the file forgot where it came from.

Requirements (`REQ-1`) and test plans (`TST-1`) use fixed prefixes, so no rename touches them.

## Deferred

**Re-titling runs inline on the rename request, with one save per node.** Card nodes exist only for
cards that have actually referenced something, so this is typically a handful and finishes in
milliseconds. A project with thousands of them would make the Save button visibly slow.

- **The trigger for acting on it:** a rename that takes long enough to notice, or a project whose
  graph is large enough to make one plausible.
- **The fix, when it comes:** batch the updates into one save rather than one per node -
  `ResourceService.RefreshCardNodeTitlesAsync` already collects the changed nodes before writing
  them, so this is a repository method away. A background job is the wrong answer: it would leave
  titles visibly stale for a while after a rename, which is the problem this solved.
- **Not a correctness issue.** A failure here does not fail the rename - the key is saved, and a
  stale cached title is cosmetic and self-heals on the next refresh.

## Open questions

1. **Should a key change need a typed confirmation?** It is one click behind a warning today, and it
   breaks every `/cards/AGP-42` link anyone has shared. The destructive paths elsewhere in the
   product ask for a typed word; this is quieter than those and less reversible than it looks.
2. **Should a duplicate name ever block?** Currently never. If it should, the interesting case is
   not creation but *renaming into* an existing name, which is the one that produces two identical
   projects in one list with no way to tell them apart.
3. **Is anything else caching a ref?** The graph was found by looking. A plugin storing a ref in its
   own tables would have the same problem and no way to be told about it - the SDK has no "the
   project key changed" event, and whether it should is a contract question.
