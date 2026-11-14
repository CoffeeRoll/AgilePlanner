# Consistent language and internationalization

> **Status:** Implemented - Section 8 records what was built: the spelling fixes and their
> guard, the per-user locale on the server, the locale mechanism in the web client, every
> page's text moved into the catalog (section 8.2), and a code on every message the API sends
> a user (section 8.3). en-US is still the only locale; adding one is now a translation job.

**Scope, as decided:** build the i18n MECHANISM and ship en-US only. No second locale yet, and no
plugin work in this effort (section 7 says what that defers and what it costs). The goal is that
adding a locale later is a translation job rather than an architecture job.

**Request:** two different things: one spelling corrected now, and support for
other languages "designed later". This spec treats them as what they are - a defect and an
architecture - and keeps them apart.

**Relates to:** `Specs/CodeStandards.md` section 4.3 (characters in source files, the nearest existing
rule), `Specs/PluginSdk.md` and `Specs/FrontendPlugins.md` (the contract plugins are held to),
`Specs/PluginPublishing.md` (what a contract change costs).

---

## 1. The request

> There is at least one instance of a British English spelling in the UI (colour). All the text
> should default to being en-us and support for other languages designed later.

Both halves are accurate. The first is smaller than it sounds and the second is larger.

## 2. What is actually true today

Audited rather than assumed, because "at least one" needed a number.

### 2.1 Four user-visible British spellings

| Where | Text |
| --- | --- |
| `AgilePlanner.ApiService/Services/BannerService.cs:172` | "Background colour must be a hex value such as #f5f5f5." |
| `AgilePlanner.ApiService/Services/BannerService.cs:197` | "Segment colour must be a hex value such as #c62828, not {color}." |
| `AgilePlanner.WebReact/src/components/BannerSettings.tsx:321` | "...one notice can mix colours and links. Colours are hex..." |
| `AgilePlanner.WebReact/src/components/BannerSettings.tsx:355` | `label="Colour"` |

All four are in the banner feature. A wider sweep for British forms (`behaviour`, `licence`,
`organisation`, `catalogue`, `-ise`, `-isation`) across `*.cs`, `*.ts` and `*.tsx` finds 99
occurrences in 54 files, and every other one is a **comment, an identifier, or a doc string** -
`licence` appears only in C# doc comments, `cancelled` only as a local variable. The identifiers
were already en-US throughout: the C# property is `BackgroundColor`, the DTO field is `color`, and
the prose drifted away from them rather than the reverse.

That matters for scope. This is not a codebase-wide dialect problem. It is four strings, written in
one sitting, by someone whose fingers default to British spelling.

### 2.2 Dates already ignore the rule entirely

`toLocaleDateString()` / `toLocaleString()` are called **32 times across 19 files**, every one of
them with no locale argument or an explicit `undefined`:

```tsx
new Date(card.createdAt).toLocaleDateString()
d.toLocaleDateString(undefined, { day: "numeric", month: "short" })
```

No argument means *the browser's* locale. So the product already mixes dialects, and more visibly
than a misspelled label: a reader whose browser is en-GB sees `16/10/2026` sitting next to en-US
prose, and one in de-DE sees `16.10.2026`. The request's premise - that the text should "default to
being en-us" - is already false for every date on every page, and nobody filed that.

This is the finding that should shape the work. Spelling is a typo; formatting is a decision nobody
made.

### 2.3 There is no i18n infrastructure, and nowhere to put a preference

- No i18n library, in either `package.json`. No message catalogs, no locale context, no `lang`
  attribute management.
- `SystemSetting` is instance-wide key/value; `PluginSetting` is per plugin. **There is no
  per-user settings table**, and `User` carries no preference columns. A user-chosen locale has
  nowhere to live today.
- The server produces user-visible prose. `BannerService` returns `(null, "Background colour must
  be a hex value such as #f5f5f5.")` and the UI displays that string verbatim. The same pattern
  runs through validation across the API.

### 2.4 Plugins contribute text the host never sees

`PluginHost` is the entire surface a frontend plugin is handed:

```ts
export interface PluginHost {
  /** The plugin's own id, as declared in its manifest. Scopes anything the host looks up. */
  id: string;
}
```

Plugins return plain strings, resolved once when the factory runs:

```ts
export interface ProjectNavItem {
  label: string;
  ...
}
```

So a plugin's navigation label, its route titles, its slot content and its own component text are
English baked in at build time, with no way to ask the host what language the reader wants. Five
first-party plugins ship this way, and the template a third party copies does too.

---

## 3. Decision: en-US is the source language

**Rule.** All user-visible text, in core and in first-party plugins, is written in en-US. This
covers UI strings, server messages that reach a user, email and notification bodies, and plugin
manifest `name`/`summary`. It also covers comments and identifiers, which are already consistent
and cost nothing to keep that way.

**Why en-US rather than en-GB:** the identifiers, the DTO field names and the public SDK surface are
already en-US (`color`, `BackgroundColor`, `ProviderChipColor`), as is every dependency's API. A
product whose labels say "Colour" while its own API says `color` makes translators and plugin
authors reconcile two dialects for no benefit.

**Where the rule lives:** `Specs/CodeStandards.md`, as a new section 4.4 beside the character rule in
section 4.3. Same shape of rule, same place to look.

**Not covered:** user-authored content. Banner text, card titles, comments and project names are
data. The product never rewrites what somebody typed.

## 4. The immediate change

1. Correct the four strings in section 2.1.
2. Add the guard in section 4.1.
3. Add section 4.4 to `CodeStandards.md`.

Deliberately **not** in this step: the 32 date calls. Fixing those means deciding what locale the
app formats in, which is section 6, and a half-decision there would be worse than the current honest
inconsistency.

### 4.1 A guard, because nobody catches this by eye

The ASCII sweep taught this the expensive way: a rule about characters in source files cannot be
enforced by review. The same applies here, and the evidence is that four instances shipped through
a review that was looking at the code.

A `vitest` test over the source tree, matching a word list of British forms whose en-US spelling
differs, failing with file and line. It belongs beside the existing source-level tests rather than
in a lint config, because the repo already keeps this kind of rule as a test that fails.

Two things it must get right or it will be disabled within a month:

- **Scope it to text, not tokens.** `cancelled` as a local variable is fine; `label="Colour"` is
  not. The practical rule is to match inside string literals and JSX text and ignore the rest,
  accepting that a comment saying "colour" slips through. A stricter version that flags comments is
  defensible - comments are code here - but it should be a separate, noisier opt-in.
- **Allow deliberate exceptions.** A quoted error message from a dependency, or a proper noun, will
  eventually need to stay. One suppression comment, and a test that asserts suppressions carry a
  reason.

## 5. Designing for other languages

Everything below is unbuilt. The point of writing it now is that two decisions in it are expensive
to reverse once plugins exist in the wild, and plugins exist now.

### 5.1 Where the locale comes from

In order, first match wins:

1. An explicit user preference, stored server-side (below).
2. `navigator.languages`.
3. `en-US`.

**Not the Keycloak `locale` claim.** It was considered and is not worth it. Because (1) persists
the preference, the claim could only ever matter on a user's first sign-in, before they have set
anything - and it is empty unless the realm has internationalization enabled AND that user chose a
language in Keycloak's account console. On a fresh realm that is nobody, so the practical effect is
a third source that is almost always blank, bought with a realm setting, a protocol mapper and a
provisioner change. `navigator.languages` is a better first guess and costs nothing.

What would change the answer: an organization that wants language managed centrally in its
directory, for all the companion services at once rather than per app. Then the claim is the only
mechanism that works, and the mapper is the same shape as the `groups` one the provisioner already
adds for ArtifactKeeper.

(1) needs somewhere to live, and there is nowhere (section 2.3). Two options:

| Option | For | Against |
| --- | --- | --- |
| A column on `User` | One migration, trivially queryable, no new concepts | `User` becomes the dumping ground for every future preference |
| A `UserSetting` key/value table, mirroring `SystemSetting` | Matches a pattern already in the schema; the next preference is free | A table and a repository for one string |

**Decided: a `UserSetting` table.** The preference is persisted server-side rather than in the
browser, so signing in on a second device does not mean setting it again - which is the whole
reason to store it at all. Not a column on `User`, because "theme", "density", "default project"
and "notification channel" are all obviously coming, and the banner dismissal work already wanted
per-user state and settled for `localStorage` precisely because there was nowhere server-side to
put it. One table pays for several features.

**As built.** `GET/PUT /api/v1/users/me/preferences` stores the choice and returns it with the list
of supported locales, so the list lives in one place (`SupportedLocales.cs`) rather than being
repeated in the client. In the web client, `negotiateLocale` (`src/i18n/negotiate.ts`) applies the
order above, and `LocaleGate` holds the app back until the server has answered, so the first screen
is already in the right language. A failed request still settles, on en-US. A preference is not
worth a page that never loads. The user picks a language on the Settings page.

Two consequences, both deliberate:

- **Signed out, the app is en-US.** The supported list arrives with the user's preferences, which
  need a session. This matters once a second locale exists, for the welcome page only, and the
  fix then is to serve the list without a session.
- **A change of locale remounts the app** rather than re-rendering it. Dates held in a `useMemo`,
  or a chart's axis labels, would otherwise keep the old locale until their data changed. A
  language change is rare and deliberate, and unsaved input on the page is the price.

### 5.2 Catalogs: keys, not source text

Two conventions exist. Source text as the key (`t("Background color must be a hex value")`) or
symbolic keys (`t("banner.error.backgroundColor")`).

**Recommendation: symbolic keys**, namespaced by feature. Source-as-key reads better in the diff
and is genuinely faster to adopt, and it breaks every translation the moment someone fixes a typo
in the English - which, given section 2.1 is literally a typo-fixing exercise, is not a hypothetical here.

**As built.** One file per feature, `src/i18n/locales/en-US/<feature>.json`, joined in that
folder's `index.ts` under the feature's name, so `settings.json` holds the keys that start
`settings.`. One namespace, so a call site never names one. One file per feature rather than one
for everything, because phase 4 moves the interface a feature at a time: each step adds its own
file instead of editing one that every other open branch is editing too. A plural is stored the
i18next way, `count_one` and `count_other`, and called as `t("count", { count })`.

### 5.3 Library

| Option | Verdict |
| --- | --- |
| `react-i18next` | **Recommended.** Carries the pieces that are tedious and easy to get wrong: plural rules per locale, interpolation, lazy namespace loading, a React context and hook. Lazy namespaces matter for plugins (section 7.2). |
| FormatJS / `react-intl` | Equivalent in capability, ICU message syntax is more precise for plurals and gender. Heavier, and the ICU syntax is a second thing for a plugin author to learn. |
| Hand-rolled | Rejected. The repo's preference for few dependencies is real, but plural rules for ~40 locales are not a thing to write, and `Intl.PluralRules` only solves the selection, not the catalogs, loading or React integration. |

### 5.4 Dates, numbers and the `lang` attribute

Once there is an app locale, every `toLocaleDateString()` call passes it explicitly, and
`document.documentElement.lang` is set from it. Formatting goes through a small number of shared
helpers rather than 32 call sites, so the next change of mind is one edit. `Intl` does the work; no
date library is needed for this.

**As built.** `formatDate(value, format)` in `src/format.ts` reads the locale from the i18next
instance and offers six named formats (`date`, `dateTime`, `monthDay`, `monthDayYear`, `monthYear`,
`weekdayMonthDay`). Each one prints exactly what the call it replaced printed in en-US, so moving
the 32 calls changed nothing for an en-US reader. What changed is everyone else: a reader whose
browser is en-GB or de-DE now sees en-US dates, matching the en-US text around them.
`src/localeFormatting.test.ts` fails on any `toLocaleDateString()`, `toLocaleString()` or
`Intl` formatter outside `format.ts`, with the file and line. The i18next instance also sets
`lang`, so the attribute cannot disagree with the text.

**Numbers are not done, on purpose.** Unlike dates, they do not follow the browser today:
`toFixed` and template strings always print `1.5`, so there is nothing inconsistent to fix while
en-US is the only locale. Most of them sit inside sentences ("3/5 tasks (60%)"), and phase 4 moves
those sentences into catalogs, where i18next formats the numbers in the same locale. A standalone
helper now would have no callers. The guard already rejects `n.toLocaleString()`, so a number that
needs formatting before then gets a helper in `format.ts`.

**Lists have one.** `formatList()` in `format.ts`, added with the board in phase 4, joins names in
the app's locale through `Intl.ListFormat`. A hand-written `join(", ")` is English punctuation; in
en-US the two print the same, so the change shows only in other locales. The guard rejects a bare
`Intl.ListFormat` like the other formatters.

**Relative times too.** `timeAgo()` built "2d ago" by hand until phase 4 moved it onto
`Intl.RelativeTimeFormat`, narrow and always numeric, which in en-US prints exactly the same
("5m ago", "1d ago", never "yesterday"). Intl has no "just now", so that one is in the
catalog.

**Not covered: sorting.** `localeCompare` (22 calls) still sorts in the browser's locale. It waits
for a second locale, where a difference in order can actually be seen and checked.

### 5.5 Right-to-left

Out of scope. MUI supports it through `direction` on the theme plus a stylis plugin, which is two
lines; the real cost is auditing hard-coded `marginLeft`, `textAlign: "left"` and chevron icons
across the UI. With no second locale chosen, there is nothing to verify such an audit against, so
it waits for a locale that actually needs it.

## 6. Server-side text

The server currently writes prose for users (section 2.3). Three ways out:

| Option | Consequence |
| --- | --- |
| Localize on the server via `Accept-Language` | Resource files per locale in the API, and every plugin backend needs the same. The server starts owning presentation. |
| Return codes and data; the client renders text | Correct separation, and the client already has the catalogs. A large refactor: every validation message becomes a code plus arguments. |
| **Hybrid** | Codes for anything a user reads; prose stays for logs, operator-facing errors and the deployment's own diagnostics. |

**Recommendation: the hybrid**, phased. Note the cost honestly: this codebase's error messages are
unusually specific, and that specificity is a feature - "No configured catalog offers
'AgilePlanner.Plugins.Triage' 2.0.0" tells an administrator exactly what went wrong. Flattening
those into codes would be a real loss, so the split is not "server messages are bad" but "a message
a user sees needs a code; a message an operator sees needs detail".

**Decided in section 8.3:** a code does not replace the prose. It travels beside it, with the
message's specifics as arguments, so nothing an administrator reads today gets vaguer.

## 7. Plugins

This is the part that constrains the design, because the contract is published and five plugins
plus a template consume it.

### 7.1 The locale has to reach the plugin

Add it to `PluginHost`:

```ts
export interface PluginHost {
  id: string;
  /** The active locale, e.g. "en-US". */
  locale: string;
  /** Translate a key from this plugin's own namespace. */
  t: (key: string, vars?: Record<string, string | number>) => string;
}
```

Additive, so it is a **minor** SDK bump, not a major. `SDK_MAJOR` stays 3 and no installed plugin
is refused by the loader. A plugin built against the older contract simply never calls `t`.

### 7.2 Plugins own their translations; the host must not

A plugin's catalogs ship with the plugin, not in core. The host owns the active locale and the
mechanism; the plugin owns its words. Anything else means a plugin cannot be translated without a
core release, which defeats the point of the plugin boundary.

Two mechanisms, both workable:

- **Bundled.** The plugin imports its own catalogs and registers them with `host` at factory time.
  Simplest, and costs bundle size for every locale whether or not it is used.
- **Fetched.** The plugin ships `locales/<locale>.json` beside its bundle, served from the same
  plugin asset route the frontend module already comes from, and registered as a lazy namespace.
  More moving parts, and the only option that scales past a handful of locales.

**Recommendation: fetched**, with bundling allowed for a plugin that only ships one or two locales.
The asset route exists already, so this is cheaper than it sounds.

> **Deferred to a later effort.** All of section 7 is out of scope here. Core gets the mechanism
> first; plugins keep their build-time English and simply do not participate. Nothing breaks: a
> plugin that never calls `t` renders exactly as it does today.
>
> **That effort is planned now,** in `Specs/Internationalization.md` in the AgilePlanner.Plugins
> repository, which settles the questions this section left open: each plugin's catalogs come
> from its package's `locales/` folder into a namespace named after its package id, plugins get
> core's own `useTranslation` and `Trans` through the SDK, and a plugin's codes read
> `<package id>:<name>`. Its first phase, the mechanism in core, is built as contract 3.2.

### 7.3 The staleness trap, and why it does not force a major bump

`ProjectNavItem.label` is a `string`, produced once when the factory runs. If the reader changes
language without a reload, every plugin label is stale, and the host cannot fix that for them -
the string is already a string.

The obvious repair is to make labels lazy, which looks like a breaking change to a published
contract. It is not, if the type becomes a **union**:

```ts
label: string | (() => string);
```

Every existing plugin still satisfies it, so `SDK_MAJOR` stays 3; the host resolves the value at
render time; a plugin that wants to follow the locale returns a function. The same applies to route
titles and slot labels.

**Correcting the first draft of this spec,** which claimed that deferring this converts a minor
bump into a major one. It does not. The union is backwards compatible whenever it is made, so
deferring the whole of section 7 costs nothing in version terms.

The ordering that does matter is *within* the plugin effort: ship `t` and the lazy labels
together. Shipping `t` on its own invites authors to compute labels eagerly - `label: host.t(...)`
reads perfectly and can never become reactive - and correcting that afterwards is a behavioural
migration every author has to act on, even though the type change itself stays additive. One
release with both, not two with one each.

### 7.4 Plugin metadata in the catalog

`catalog.json` carries each plugin's `name`, `summary` and publisher, rendered on the Plugins
administration page. Localizing it means the catalog entry's `name` becomes either a string or a
locale map, and the generator derives it from the csproj and `package.json`, which have one
description each.

**Defer.** It is an administrator-only surface, the schema change is additive whenever it happens,
and the mechanism it needs (locale maps in a static document) is unrelated to everything above.

### 7.5 Plugin backends

A plugin controller returning `Invalid("...")` has the same problem as core's. Same hybrid rule,
same phase. The SDK should offer the code-and-arguments shape so plugin authors are not inventing
their own.

## 8. Sequencing

Scoped to the mechanism, en-US only.

| Phase | What | Gate | Status |
| --- | --- | --- | --- |
| 1 | Fix the four strings; add the guard; add `CodeStandards.md` section 4.4 | None. Do now. | Built |
| 2 | `UserSetting` table and the per-user locale endpoint | None | Built |
| 3 | `react-i18next`, locale negotiation, `lang` attribute; a shared date helper; the 32 call sites pass the app locale explicitly | Phase 2 | Built |
| 4 | Core UI strings into catalogs, feature by feature, en-US only, with the numbers inside them (section 5.4) | Phase 3 | Built (8.2) |
| 5 | Server message codes for anything a user reads; prose stays for operators | Phase 4 | Built (8.3) |

Phases 1 to 3 are the ones that change the architecture. Phase 4 is bulk work that can proceed a
page at a time without blocking anything, and phase 5 is the only part that touches the API's
contract.

**Out of this effort:** all plugin work (section 7), right-to-left (section 5.5), plugin catalog
metadata (section 7.4), and any second locale. Each is noted where it would attach.

### 8.1 How this gets proved without a second locale

A mechanism with one locale is easy to ship broken, because every string still renders correctly
whether or not it goes through `t`. Three checks that work with en-US alone:

- The guard from section 4.1, extended: once a feature's strings are in catalogs, a test asserts no
  user-visible literal remains in that feature's components.
- A pseudo-locale, off by default - `en-XA`, every string wrapped in brackets and padded.
  Anything unbracketed on screen never went through `t`. This is the cheap version of a second
  locale and is worth having even though no real locale ships.
- Catalog completeness: a test that every key referenced in source exists in `en-US.json`, and that
  the file carries no key nothing references.

Built in phase 3, with the first catalog: the completeness check, in two halves. A key used but
missing is a type error, because `i18next.d.ts` types `t` against the en-US catalog. A key present
but unused fails `src/i18n/catalog.test.ts`. The spelling guard also reads the catalog now, since
that is where user-visible text goes as it moves behind `t`; a guard that read only source files
would check less with every string translated. The other two checks were built at the start of
phase 4 (section 8.2).

Added during phase 4: the same test checks that every plural has both English forms, `_one` and
`_other`. With one missing, i18next shows the raw key for the count that form covers, and most
plurals are shown only by components no test renders.

### 8.2 Phase 4, a feature at a time

The first phase 4 change built the tooling and moved the Settings page with it. Each later change
moves one feature area and nothing else.

**The guard.** `src/i18n/untranslated.test.ts` reads every source file with the TypeScript parser
and fails on text a user reads that is written in the source rather than the catalog: JSX text, a
display attribute or property (`label="..."`, `title: "..."`), a string rendered directly, or a
sentence anywhere. Every file is held to it except the ones on its `WAITING` list, which at the
start was 88 files and about 1,600 strings: the rest of this phase, written down. The list only
shrinks. A file whose text has all moved fails until it comes off, and a new file is held to the
rule from its first line, so the backlog cannot grow while it is being worked through. It emptied
with step 11 and was removed, so every file is held to the guard now. A literal
that has to stay, such as a product name, is marked `i18n-exempt:` with the reason, and a bare
marker fails.

Parsed rather than matched a line at a time, unlike the spelling guard. A miss there costs one
misspelling; a false alarm here would make a finished file need excuses to pass. The two Vite
plugins under `src/plugin-sdk/` are skipped, because they run at build time and their messages are
for the developer running the build.

It gets sharper as features move, because each one shows it something it missed. So far it also
follows a value through conditions and templates into a display attribute, reads the defaults of
display props, reads what a function named for display text returns (`projectTypeLabel()`), and
reads a `note:` or a `name:` property (`{ name: "Unassigned" }`, but not a form field's
`name="email"`). Sharpening it can put a file back on the list: `sprintBrowse.ts` went on when the
function rule found its "3 days left". A catalog key held as data, as in the project-type list, is not text; it
is translated where it is shown, and only a key the catalog really has gets through.

**The pseudo-locale.** `en-XA` brackets, accents and pads every catalog string, so text without
brackets on screen never went through `t`. It covers what the parser cannot see, such as a word in
an array of options. It was planned as development-only. It ships in every build instead, behind
a switch nothing in the interface writes, so it works on a deployed instance, which is where this
gets tested:

    localStorage.setItem("agileplanner.i18n.pseudo", "1")      then reload
    localStorage.removeItem("agileplanner.i18n.pseudo")        then reload, to switch off

**The order.** One change per area, so each one can be reviewed, and reverted, on its own:

1. Settings (done, with the tooling)
2. The app shell: navigation, the welcome page, banners, search, the update prompt (done, with
   the shared pieces below)
3. Dashboard and projects (done)
4. Boards and cards, in two changes because together they are some 230 strings: the board, its
   quick-add and card markers, then the card editor (both done)
5. Sprints and planning, in two changes: the planning page and its buckets, then the sprint pages
   (both done)
6. Epics, the timeline and programs, in three changes: the epic pages, the timeline, then
   programs (all done)
7. Requirements (done)
8. Test plans and runs (done)
9. Reports, the archive, import and export, with search (done). Steps 7 to 9 went as one
   change, a commit per step
10. Project settings (done)
11. System settings and plugins (done). Steps 10 and 11 went as one change

The `WAITING` list was the file-level truth. It emptied with step 11 and was removed: phase 4 is
done. The exemptions left are values that read the same in any language: example addresses,
paths and hex colors in placeholders, and a shell command.

**Shared words go in `common.json`**: the product name, Cancel, Delete, the generic "Something went
wrong." Only words that mean the same in every context belong there. Anything whose wording could
differ by screen, even if it is the same English today, gets a key in its own feature's file, so a
translator can choose differently for each place.

**Grammar belongs to the catalog, not the code.** Code that builds English had to stop doing so as
each feature moved: appending "s" for a plural, swapping a noun into a shared sentence, splicing an
optional clause mid-sentence, lowercasing a name to sit inside one. Each became whole phrases per
case, real plural forms, or, for casing, a `{{type, lowercase}}` formatter (registered in
`i18n/index.ts`) that English uses and German, which capitalizes nouns, leaves out.

**Markup inside a sentence goes through `<Trans>`**, as in the complete-sprint dialog's
"<b>3 unfinished items (8 pts)</b> will return to the backlog". The catalog holds the whole
sentence with its tags, so a translation can move the bold part where its word order needs it,
rather than code fixing the bold part first and the rest after. Only numbers are interpolated into
such a string: user text could be read as markup.

A component with no words of its own, like the program timeline's icon, is a self-closing tag
(`<icon/>`). The same kind of tag carries text that has to sit inside such a sentence, like the
import preview's card refs: the component brings the text as its children
(`first: <span>{ref}</span>`), and React renders children as text, so it can never be read as
markup. A tag that wraps words must not be named after an HTML void element such as `link`,
`img` or `br`: `<Trans>` parses tags as HTML does, closes those on the spot, and leaves the words
outside. The timeline's first draft did exactly that with `<link>`; `catalog.test.ts` checks for
it now.

**Exported files follow their reader.** The program and sprint report CSVs are read by people in
a spreadsheet and never imported back, so their column headers are translated; their file names
stay as they are. The task export, which the app does read back in, is JSON whose field names
are a format rather than text, so a file exported in one language imports in any other. Only
the dialogs around it are translated.

### 8.3 Phase 5, server message codes

**What the API sends today.** Every rejection is already RFC 7807 ProblemDetails, through
`PlannerControllerBase.Invalid(detail)` and `Invalid(detail, extensions)`, and the plugin exception
filter adds structured fields (`plugin`, `capability`, `limit`) beside its detail. What a user
reads, though, is the English `detail`, and it is written in three kinds of place:

- **Rules thrown as exceptions.** About 27 exceptions with messages, most in the card, program and
  workflow services, passed through by controllers as `Invalid(ex.Message)`.
- **Validation strings.** About 40 literals returned straight from controllers and stores: banners,
  the partner-apps menu, user preferences, card types, link types, card links, members, sprints,
  test runs, the resource resolver, plugin catalogs, installs and settings, and the rate limiter.
  Two endpoints still answer with a bare string rather than ProblemDetails (`Conflict("...")` in
  test runs, `NotFound("...")` in card types), and two DTOs carry an English explanation in a
  successful response (`PartnerAppDto.Detail`, `TelemetryStatusDto.Detail`).
- **The import preview.** About 20 blockers and notices in `TaskImportService` and `ImportResolver`,
  several with the count built into the English ("{n} link(s) point outside this file").

Log lines, the deployment's startup diagnostics and model-binding errors stay prose. Logs are for
operators, and a 400 from `[ApiController]` validation means the client sent something it should
have caught, so its reader is a developer.

**The client reads errors three ways.** `apiErrorMessage` understands ProblemDetails, and 9 files
use it. About 18 test `e instanceof Error` instead, which an RTK Query rejection never is, so the
server's message is replaced by "Something went wrong." there. Seven call sites read `e.data` as a
string; it has been an object since the API moved to ProblemDetails, and rendering it either
crashes the page, because React will not render an object, or prints "[object Object]".

**Decision (question 6): codes sit alongside the prose.** A coded error carries:

- `code`: a stable dotted identifier named by area, like the catalog keys (`programs.childCycle`),
  never reused for a different meaning.
- `args`: the values the message needs, as values: counts as numbers, calendar days as ISO dates,
  names and refs as given. The client formats and pluralizes them.
- `detail`: the English sentence, unchanged, for logs, curl, operators, plugins that do not know
  the code, and a client older than its catalog.

The client renders `errors.<code>` with `args` when its catalog has the key, and falls back to
`detail` when it does not, so a missing entry regresses to today's English, never to a blank or a
raw code. This keeps what section 6 calls a feature: the specifics travel as arguments, so "No
configured catalog offers {package} {version}" is exactly as precise in every language.

**Steps.** Steps 1 and 2 set things up and go as one PR each. Steps 3 to 5 are the same change in
different areas, so they go as one PR with a commit per area, the way phase 4 finished. Steps 6
and 7 close it out together.

1. **One way to read an error, client only (done).** Every catch goes through `apiErrorMessage`:
   37 sites in 28 files, which tested `instanceof Error`, read `data` as a string, or read a
   `data.message` the API never sends. `errorReading.test.ts` fails on any of those forms outside
   `apiError.ts`. It fixed the crash, and put the server's own messages back where they had been
   replaced: board rule violations and every plugin install error had been showing a generic
   one. The task export, which reads its response outside RTK Query, had been showing the raw
   JSON of a ProblemDetails body; `exportFailureMessage` reads it the same way now.
2. **The contract, proven on banners (done).** On the server, a new `Errors` namespace:
   `ApiError` (code, detail, args; it moved into the plugin SDK in step 6); `ApiErrorException`,
   which carries one and is deliberately
   not an `InvalidOperationException`, so the controllers' existing catch blocks cannot swallow
   its code; `Invalid(ApiError)` on `PlannerControllerBase`; and `ApiErrorExceptionFilter`,
   registered globally beside the plugin filter, which answers the exception with the same 400.
   Each area declares its codes and their English together, in one class of factories
   (`BannerErrors`). On the client, `apiErrorMessage` renders `errors.<code>` with `args` and
   falls back to `detail`, passing the arguments as i18next's `replace` so none can be read as
   an option; a new `errors.json` catalog; and a `day` formatter beside `lowercase`
   (`{{start, day}}`), which reads an ISO date with `parseDay` so the day does not slip west of
   UTC. The banners' eight messages are the first codes, end to end. The frontend's unused-key
   check skips `errors.*`, because no source names one, and `ApiErrorTests` checks them from
   the server's side instead: every declared code has an entry and every entry a code, each
   sentence is sent the values it names, a plural gets a `count`, and no code is declared
   twice. That check was planned for step 7 and came forward, so steps 3 to 5 cannot leave a
   code without its sentence.
3. **Rules thrown as exceptions (done).** Services throw `ApiErrorException` for anything a
   user reads, and the controllers' twelve `catch (InvalidOperationException ex) { return
   Invalid(ex.Message); }` blocks are gone. Those blocks also turned any framework
   `InvalidOperationException` raised inside the call (LINQ's "Sequence contains no elements",
   for one) into a 400 carrying that text, so removing them closed a leak too. Cards, programs,
   workflows, columns, projects, export and import. A range's open end, which the English wrote
   as "open", reaches the `day` formatter as an empty string, because i18next never hands a
   formatter a null.
4. **Validation strings (done).** Every literal `Invalid("...")`, and the strings the partner-apps
   menu and user preferences returned. The bare-string responses were three, not two (adding a
   member who is not a user answered `NotFound("User not found")` as well), and with the rate
   limiter's plain-text 429 they are ProblemDetails with codes, through `Problem(ApiError,
   status)`. The plugin install, catalog, restart and settings refusals and every installer
   result are coded; a successful install is written from the client's own catalog, and the
   server's English success message stays in the response for scripts. The explanations in
   successful responses travel as a `MessageDto` (code, args, detail) beside the English member
   they explain (`DetailCoded` beside `Detail`, `BlockersCoded` beside `Blockers`, and so on),
   mapped from `ApiError` by `ApiErrorProfile` and written by the client's `apiMessageText`.
   They first replaced those members, which changed five members' types in the published DTO
   contract, where that needs a major (Specs/DtoContractPackaging.md); the next change put
   them beside the members instead. There are three: the two the survey found, and
   a third it missed, the reason a plugin version is incompatible. That one was a sentence
   fragment the UI put after a version number; it is now a whole sentence naming the plugin and
   version, and the install refusal too. Two pieces of text stay English inside a coded
   sentence, because they are diagnostics: why a package could not be unpacked, and why a
   plugin catalog could not be read.
5. **The import preview (done).** Blockers, notices and `ImportResolver`'s notes are coded, and
   "link(s)" and its kind are real plural forms. Notices are still grouped by cause, now keyed
   by the English their code and arguments produce.

   Steps 2 to 5 declare 101 codes in 19 areas, each beside its English in one factory class per
   area under `AgilePlanner.ApiService/Errors`.
6. **The SDK's shape (done).** `ApiError` moved into the plugin SDK, and `PluginControllerBase`
   has `Invalid(ApiError)`, so a plugin's controller refuses in the host's shape. The plugin
   filter puts codes on its two cases (`plugins.accessDenied`, `plugins.quotaExceeded`) beside
   the fields it already sent; a denial's reason stays English, as a diagnostic. An added type
   and an added method, plus the DTOs' `MessageDto`: the contract moved a minor, to 3.1.0, and a
   3.1 host loads plugins built against 3.0. Plugins coding their own messages, in their own
   namespace and translated by their own catalogs, stays with the deferred plugin work
   (section 7.5); until then the client shows a plugin's detail.
7. **Guards (done).** `Invalid(string)` is gone, so the compiler holds every controller to a
   code. `ErrorShapeTests` fails on an `InvalidOperationException` constructed with a message
   anywhere in the services' namespace, which the compiler cannot see; it reads the IL, the
   compiler's nested types included, so async bodies and lambdas are covered. (The check that
   the codes and the catalog match came forward to step 2, and the server tests moved from
   asserting English to asserting codes as steps 3 to 5 went, which also stops them breaking
   when a sentence is reworded.)

**Out of phase 5:** a second locale (there is still none), model-binding messages and log text,
for the reasons above.

## 9. Rejected

| Option | Why not |
| --- | --- |
| Adopt en-GB instead | Every identifier, DTO field and dependency API is already en-US (section 3) |
| Fix the dates now, with the spelling | Requires choosing the app locale, which is phase 2. A half-answer here is worse than today's visible inconsistency |
| Machine-translate the first locale to prove the pipeline | Proves the plumbing and nothing about the product. A real locale with real review, or none |
| Let plugins read the host's catalogs | Couples a plugin's words to a core release and breaks the plugin boundary (section 7.2) |
| Localize user-authored content | Banner text, card titles and comments are data, not product text (section 3) |

## 10. Questions, answered

Resolved on 2026-10-16:

1. **`UserSetting` table or a column on `User`?** The table (section 5.1). The preference persists
   server-side so a second device does not start from scratch.
2. **Which locale is the second one?** None yet. This effort builds the mechanism and ships en-US,
   which removes right-to-left and non-trivial plural rules from scope (sections 5.3, 5.5).
3. **Should the provisioner add a Keycloak `locale` claim mapper?** No - see section 5.1 for why it
   would be a usually-empty third source, and the one condition that would change the answer.
4. **Do plugins get translated in lockstep?** No. Deferred entirely (section 7), which costs
   nothing in SDK version terms; the only constraint carried forward is that `t` and lazy labels
   ship in the same release.

Resolved on 2026-10-17:

6. **Do phase 5's codes replace the server's prose or sit alongside it?** Alongside (section
   8.3). A code and its arguments for the client to render, with the English `detail` kept for
   operators, for anything that does not know the code, and as the fallback when the catalog
   has no entry.

Still open:

5. Whether the guard in section 4.1 should flag comments as well as user-visible strings. Comments
   are code by this repo's convention, which argues yes; the noise argues for a separate opt-in.
   Decide when writing it.
