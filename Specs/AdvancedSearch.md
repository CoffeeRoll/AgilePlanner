# Advanced search

> **Status:** Partial - phases 1 to 3 are built: the server (model, syntax, compiler,
> `POST cards/search`), the search page, and plugin fields. Phases 4 to 6 are not. Measured
> against `dev` at `e988c08` (2026-10-29).

Searching work items by any field, including the fields plugins add, from one query bar.

**The recommendation, in one paragraph.** Not a JQL clone, and nothing SQL-like. One structured
filter that the server understands (D1), written two ways that convert into each other without
loss:

- a **visual builder** of filter chips (D3);
- a **compact text syntax** in the style of GitHub and Linear search, for people who type (D2):

  ```
  type:bug assignee:me triage.severity:>=high due:<today -tag:wontfix "checkout timeout"
  ```

Plugin fields are addressed as `plugin.field`, and their values are read exactly as stored. The
server compiles the filter to EF Core expressions over a registry of known fields, never to SQL
text, so permissions apply first and there is nothing to inject. Conditions all hold by default,
"any of" works inside a field, and one level of OR groups (`(assignee:me OR creator:me)`) is
there from the start. History queries can come later without changing the model's shape.

## What exists today

### The search page

[`SearchPage.tsx`](../AgilePlanner.WebReact/src/pages/SearchPage.tsx) calls `GET
/api/v1/cards/query`. That fills a `CardQuery`
([`ICardRepository.cs`](../AgilePlanner.ApiService/Repositories/Interfaces/ICardRepository.cs)),
which [`CardRepository.QueryAsync`](../AgilePlanner.ApiService/Repositories/CardRepository.cs)
runs. It offers:

- **six filters:** project, type, state, assignee, one tag, and a search term;
- **the term matches the title or a ref** (`AGP-42`, or a bare `42`), as `lower(title) LIKE
  '%term%'`. It does not reach the description or comments;
- **one sort key.** A `TODO` in `QueryAsync` asks for more ("sort by state then by due date");
- **offset paging**, with a total for "N results".

Two things already depend on that query object, and benefit when it grows:

- **Export.** `TaskExportScope` has a `Query` kind that takes the same `CardQuery`, so the search
  page's Export button exports every match. Anything the search can express, export can too.
- **Typeahead.** `SearchAsync` and `SearchAcrossAsync` serve the link and parent pickers with
  the same title-or-ref matching.

The board and the planning page do not search. They load the whole project's cards and filter
in the browser. [DataView](DataView.md) plans a shared filter bar for the four browse pages; this
spec gives that bar a query to produce.

### The fields a work item has

From [`Card.cs`](../AgilePlanner.DataAccess.PlannerContext/Entities/Planner/Card.cs) and
`AuditableEntity`:

| Kind | Fields |
| --- | --- |
| Text | Title, Description, BlockedReason, and comments (`CardComment.Body`) |
| Identity | Project, Number (the ref), CardTypeId |
| Workflow | State (a name; New and Closed are fixed per type), CompletedAt |
| People | AssignedUserId, CreatedByUserId |
| Planning | SprintId, EpicId, ParentId, ProgramEpicId, BoardId, ColumnId, SwimlaneId |
| Numbers | Priority (1 to 5, Very low to Very high), StoryPoints, AllocatedMinutes, SpentMinutes |
| Dates | StartDate, DueDate, CreatedAt, UpdatedAt, CompletedAt |
| Flags | IsFlagged, IsBlocked |
| Lists | Tags (`text[]`) |
| Plugins | PluginState (`jsonb`) |
| Related | Card links (`CardLink`, typed), references (`ResourceLink`, `ResourceRef`) |

### Plugin fields

A plugin adds fields through `ICardFieldContributor`
([`ICardFieldContributor.cs`](../AgilePlanner.PluginSdk/ICardFieldContributor.cs)):

- **The declaration.** Each `CardFieldDefinition` has a key, a label and a type: `text`,
  `number`, `date` or `select` (with ordered `Options`).
- **The storage.** Values live in the card's `PluginState`, under the contributor's key:
  `{ "triage": { "severity": "High" } }`. The Triage plugin is the working example. It declares
  `severity` and `outcome` (selects), `notes` (text) and `dueBy` (a date its lifecycle hook
  stamps on new bugs).
- **The gate.** `GET /api/v1/cards/fields` serves only the contributors enabled for a project.
  Disabling a plugin hides its fields but keeps the stored values.

Three facts about that storage shape the design:

1. **Values are stored as trimmed strings, whatever the declared type.**
   `PluginStateWriter.AcceptDeclared` checks the key against the declaration, not the value.
   - **Through the card editor, the strings already have one shape per type.** A select is a
     dropdown of the options, a number field is a number input (always `12.5`, whatever the
     locale), and a date field is a date input (always `2026-10-29`).
   - **Through the API or a hook**, anything can arrive.

   Search reads every value as it is and never rewrites one (D6).
2. **Lifecycle hooks can write any JSON value**, and keys that no field declares. Only declared
   fields are searchable, so a hook's private data stays private.
3. **The gate is per project.** A search across several projects meets the same field enabled in
   some and disabled in others.

### Indexes

Nothing indexes text or plugin data:

- **Title search** is a `LIKE '%term%'` over `lower(title)`, which cannot use a B-tree index.
- **`PluginState`** has no GIN index, and **`Tags`** (`text[]`) has none either.

That is fine at the sizes a planning tool reaches. D7 says how to tell when it stops being fine.

## What people need to ask

The design is measured against these. They are the questions a search page exists to answer:

| # | Question | In the syntax (D2) |
| ---: | --- | --- |
| 1 | My open bugs in this sprint | `type:bug assignee:me sprint:current is:open` |
| 2 | Unassigned stories in Apollo | `project:APOL type:story assignee:none` |
| 3 | Everything overdue, across my projects | `is:overdue` |
| 4 | Critical or high severity, still pending triage | `triage.severity:critical,high triage.outcome:pending` |
| 5 | Bugs created in the last seven days | `type:bug created:>=-7d` |
| 6 | Due this week, with no estimate | `due:<=+7d -has:points` |
| 7 | Blocked or flagged, in the current sprint | `is:blocked,flagged sprint:current` |
| 8 | Tagged regression, not tagged wontfix | `tag:regression -tag:wontfix` |
| 9 | "checkout timeout" in the description or comments | `"checkout timeout"`, or `comment:"checkout timeout"` |
| 10 | Unfinished work in an epic, by priority then due date | `epic:AGP-12 is:open sort:-priority,due` |

All ten fit the same pattern:

- conditions that must all hold;
- "any of" inside a single field (critical or high, blocked or flagged);
- negation, ranges, and free text.

One more shape comes up as soon as people save searches: an OR across different fields, such as
"assigned to me or created by me", or "high-severity bugs or stories over 8 points". That is one
level of grouping, which the model supports from the start (D1). None of these needs deeper
nesting or functions over history. That is the case for the recommendation below.

## Recommendation: not JQL, and not SQL

JQL is a real query language: AND, OR and NOT with precedence and parentheses, functions such as
`membersOf()` and `openSprints()`, history operators (`WAS`, `CHANGED`), and `ORDER BY`. Building
one means:

- **a grammar** with precedence, error recovery and position-accurate messages;
- **autocomplete** that understands where the cursor is in that grammar;
- **a builder that cannot show most queries.** Nested OR does not fit on a row of chips, which is
  why Jira's own basic mode gives up and sends you to text when a query gets complex;
- **a language to document and keep stable**, since saved queries outlive versions.

The questions above need much less. A list of qualifiers, plus one level of OR groups, covers all
of them, reads at a glance, and has a property JQL lacks: **every query can be shown as chips,
and every chip row written as text**, so a user can start in the builder, see the syntax it
produces, and learn it from there.

Two commitments keep this from becoming a dead end:

- **The filter model can grow.** It is recursive in shape and capped at one level of grouping.
  Lifting that cap, or adding history operators (Sequencing, phase 6), extends the same model;
  neither is a redesign.
- **The text syntax is never SQL.** No query is ever turned into SQL text. It compiles to
  expressions over a registry of known fields (D5), so a field name the registry does not know is
  an error, not a column reference.

## Design

### D1. One filter model

Every search is this object, whether it was typed, built from chips, saved, or sent by a plugin:

```json
{
  "all": [
    { "field": "text", "op": "contains", "values": ["checkout timeout"] },
    { "field": "type", "op": "in", "values": ["Bug"] },
    { "field": "triage.severity", "op": "gte", "values": ["High"] },
    { "field": "due", "op": "lt", "values": ["today"] },
    { "field": "tag", "op": "in", "values": ["wontfix"], "negate": true },
    { "any": [
        { "all": [ { "field": "assignee", "op": "in", "values": ["me"] } ] },
        { "all": [ { "field": "creator", "op": "in", "values": ["me"] } ] }
    ] }
  ],
  "sort": [ { "field": "priority", "desc": true }, { "field": "due" } ]
}
```

- **Semantics:**
  - **`all`:** every item in it holds (AND).
  - **An item** is either a clause or an `any` group.
  - **`any`:** at least one of its alternatives holds (OR). Each alternative is an `all` list of
    clauses.
  - **Inside one clause**, the values are alternatives (OR).
  - **`negate`** inverts a clause.
  - **Free text** is a clause on the field `text`, so it can be negated or sit inside a group
    like any other clause (D7).
- **One level of grouping.** An alternative inside `any` holds clauses only, not another `any`;
  a deeper group is a diagnostic. The shape is already recursive, so lifting the cap later is a
  rule change, not a new model. One level keeps every query displayable in the builder (D3).
- **Operators:**

  | Operator | Means | Applies to |
  | --- | --- | --- |
  | `in` | One of the values | Every field |
  | `gt`, `gte`, `lt`, `lte` | Comparison | Ordered fields: numbers, dates, priority, ordered selects |
  | `between` | Two values, inclusive | Ordered fields |
  | `has` | Not empty | Every field |
  | `contains` | Substring, case-insensitive | Text fields |

- **Values are strings**, which each field resolves for itself: a user name, a sprint name, a ref,
  an ISO date, or a keyword such as `me` or `today`.

### D2. The text syntax

Words separated by spaces, all of which must hold:

| Form | Example | Means |
| --- | --- | --- |
| `field:value` | `type:bug` | Field is that value |
| `field:a,b` | `state:new,active` | Any of them |
| `-field:value` | `-tag:wontfix` | Not that value |
| `field:>v` `>=` `<` `<=` | `points:>=5` | Comparison |
| `field:a..b` | `created:2026-10-01..2026-10-31` | Inclusive range |
| `has:field` | `has:due`, `-has:assignee` | Not empty, or empty with `-` |
| `is:x` | `is:open`, `is:blocked,flagged` | Shorthands, below |
| `sort:a,-b` | `sort:-priority,due` | Sort keys; `-` means descending |
| `"phrase"` or a bare word | `"checkout timeout"` | Free text (D7) |
| A ref | `AGP-42` | That card |
| `( ... OR ... )` | `is:open (assignee:me OR creator:me)` | Any of the alternatives; the rest still all hold |
| `... OR ...` | `type:bug triage.severity:high OR type:story points:>8` | The whole query as alternatives |

- **`OR` is uppercase**, so the word "or" in a free-text phrase stays text.
- **`OR` binds loosest.** `a b OR c d` means "a and b, or c and d". Parentheses keep the
  conditions shared by both alternatives written once.
- **One level.** An `OR` inside parentheses that are already one side of an `OR` is a diagnostic
  (D1).

- **Quoting.** Values with spaces are quoted: `state:"In review"`, `sprint:"Sprint 14"`.
- **Keywords** that can appear as values:

  | Keyword | Means |
  | --- | --- |
  | `me` | The person searching |
  | `none` | Empty, the same as `-has:` |
  | `current` | The project's active sprint or sprints |
  | `today` | Today, in the user's time zone |
  | `-7d`, `+2w`, `-1m` | Relative dates: days, weeks, months |

- **`is:` shorthands**, each a named condition the server defines:

  | Shorthand | Means |
  | --- | --- |
  | `is:open`, `is:closed` | `CompletedAt` empty, or set |
  | `is:blocked`, `is:flagged` | The card's flags |
  | `is:overdue` | Open, and due before today |
  | `is:unestimated` | No story points |

  Several shorthands in one `is:` are alternatives, which is how question 7 gets its OR.
- **Plugin fields are `contributor.field`**, as stored: `triage.severity:>=high`. Every plugin
  field has a dot and no core field does, so they can never collide.
- **Case.** Keys and keywords are case-insensitive. Values match case-insensitively wherever the
  field is a name (state, type, sprint, select options).

The grammar, small enough to state in full:

```
query      := sequence (" OR " sequence)*
sequence   := item (SPACE item)*
item       := "(" sequence (" OR " sequence)+ ")" | term
term       := "-"? (qualifier | phrase | word)
qualifier  := key ":" valuelist
key        := name ("." name)?
valuelist  := value ("," value)* | cmp value | value ".." value
cmp        := ">" | ">=" | "<" | "<="
value      := word | phrase
phrase     := '"' ( [^"] | '\"' )* '"'
```

**Errors never become a partial search.** A query that does not parse, or names a field or value
the registry does not know, returns no results and a diagnostic:

- the diagnostic carries an error code (the existing `ApiError` shape), the position, and a
  suggestion ("did you mean `assignee`?");
- the search page repeats the search below the bar with that span underlined. It is not marked
  inside the input, so the underline stays put while the search is edited.

Silently dropping the clause it could not read would show a broader result that looks like the
right one.

### D3. The builder

- **An addition to the basic search, not a replacement.** The search page keeps its basic
  search, a term and a filter each for project, type, state, assignee and tag, as the default.
  A Basic / Advanced switch at the top opens the advanced search described here. Both show their
  results in the same table, with the same chosen columns.
- **Chips.** The query bar shows each clause as a chip ("Type: Bug", "Assignee: me",
  "Severity >= High"). Clicking a chip edits it, and a chip can be removed.
- **Adding a filter.** "Add filter" lists the fields from the registry (D4), grouped into core
  fields and one group per plugin, under the plugin's display name.
- **Each type gets its own value picker:**
  - people: a user search with "me" and "none";
  - sprints: the project's sprints with "current";
  - selects: their options;
  - dates: a calendar plus relative presets (today, next 7 days, last 30 days);
  - numbers: a comparison and a value.
- **"Any of" groups.** A group is a bordered box of alternative chip rows joined by "or", with
  "Add alternative" inside it. It sits in the main row like any chip, so `is:open (assignee:me OR
  creator:me)` shows as one chip and one two-row box.
- **Builder and text are one bar.** A toggle switches between chips and text. The text a builder
  produces is the canonical form of the query, so the switch never loses anything. One level of
  grouping is what makes that true for every query.
- **The URL carries the text** (`/search?query=...`), so a search is a link, and Back returns to
  the previous one. `?q=` stays the basic search's term, which the top bar's quick search hands
  over as it always has.
- **How the two stay one search.** The client never reads search text: the server does, and
  returns its reading as a filter, which the chips show. The client does write text, so that a
  chip edit becomes the link at once, with a formatter that follows the server's rule for rule
  and is tested with the server's cases.
- **Text mode suggests as you type:** field keys while a key is typed, then the field's fixed
  values, keywords and data after the colon. Enter runs the search unless a suggestion has been
  highlighted with the arrow keys.
- **Export needs one project.** An export file belongs to a project. The basic search takes it
  from its project filter, as before; the advanced search's Export is enabled when the search
  names exactly one (`project:AGP` at the top level, not negated). The export runs the same
  text, in the reader's time zone, inside that project.
- **Accessible from the start.** Chips are buttons, the pickers are keyboard-operable, and the
  result count is announced ([Accessibility](Accessibility.md), D8 and D9).

### D4. The field registry

The server holds one registry entry per searchable field. Each entry carries:

- **a key** (`assignee`, `triage.severity`) and a label key for the i18n catalogs;
- **a type**, which decides its operators and its value picker;
- **whether it sorts**;
- **how its values resolve** (`me`, names, refs, dates);
- **how it compiles** (D5).

The client reads the registry from `GET /api/v1/search/fields` and gets value suggestions from
`GET /api/v1/search/values?field=...&search=...`. It never hard-codes a field.

- **Each field as served** carries its key, its kind (which picks the value picker), its
  operators, whether it sorts, its fixed values (`is`, `priority`), its keywords (`me`, `none`,
  `current`, `today`), and whether values are suggested from the data.
- **Suggestions** are written the way a search names them, and match what was typed anywhere
  in the value or in what it names (a project's name, a person's, a card's title). Project keys,
  type names, the states and tags in use, and sprints come from the readable projects only;
  people come from the same directory as the member pickers. A field the search does not know
  has nothing to suggest, since the bar asks while the key is still being typed.
- **Plugin fields are listed where their plugin is on.** Without a project, the list has each
  plugin field whose plugin is enabled in any project the caller can read, with the projects it
  is enabled in; `?projectId=` narrows it to one project the caller can read (403 otherwise).
  Each plugin field names its plugin, its package and its declared label, so a client labels it
  from the plugin's own catalog, as the card editor does.
- **Plugin values are not suggested.** A select's options are its fixed values; the other types
  are typed.

Core fields:

| Key | Type | Notes |
| --- | --- | --- |
| `ref` | Card ref | The card itself: `ref:AGP-12,AGP-13` |
| `project` | Project | By key; only projects the caller can access |
| `type` | Card type | By name, built-in or custom |
| `state` | State | By name |
| `assignee` | User | Username or email; `me`, `none` |
| `creator` | User | The creator a card records (`CreatedByName`), matched by username; `CreatedByUserId` is never set |
| `priority` | Ordered | `veryLow` to `veryHigh`, or 1 to 5 |
| `points` | Number | Story points |
| `estimate`, `spent` | Number | Allocated and spent time, in hours (`spent:>4`) |
| `sprint` | Sprint | By name; `current`, `none` |
| `epic`, `parent`, `programEpic` | Card ref | `AGP-12`; `none` |
| `tag` | Tag list | `tag:a,b` matches either; `-tag:x` excludes. Ignores case: a value resolves to the spellings stored, and a tag no card has matches nothing |
| `start`, `due`, `created`, `updated`, `completed` | Date | Absolute, relative, or ranges |
| `title`, `description`, `blockedReason` | Text | `contains` |
| `comment` | Text | Matches any comment's body |
| `linked` | Card ref | Linked to that card, any link type (later: `linked.blocks:AGP-9`) |

Plugin fields come from `ICardFieldContributor`, one entry per declared field, keyed
`contributor.field`. Their declared type maps across:

| Declared type | Search type | Comparisons |
| --- | --- | --- |
| `text` | Text | `contains`, `has` |
| `number` | Number | Full comparisons |
| `date` | Date | Full comparisons, relative dates |
| `select` | Option | `in`; full comparisons only when the plugin declares a scale |

- **Text has no `in`.** The syntax writes `field:value` for text as "contains", so an equality
  clause on text would read back as a different search.
- **A select is a scale only when its plugin says so**, with `OptionOrder` on the declaration:
  - **`HighestFirst`:** Triage lists severity as Critical, High, Medium, Low, so
    `triage.severity:>=high` means High or Critical, and `sort:-triage.severity` puts Critical
    first.
  - **`LowestFirst`:** sizes listed S, M, L, XL, where `size:>=l` means L or XL.
  - **`None`, the default:** matched by value and by `has:`, sorted as listed, and never
    compared. An outcome such as Pending, Accepted, Rejected is not a scale, and `>=accepted`
    would mean nothing.

  No fixed rule fits every plugin: most significant first and smallest first are both common,
  and many selects are not scales at all.
- **A type the SDK does not list** reads as text, which every stored value is.

A plugin field's label is the plugin's own, translated from the plugin's catalog
([Internationalization](Internationalization.md)).

### D5. Compiling a search, and what it may see

- **Every search starts from what the caller may read.** The first condition is always
  `!IsDeleted && accessibleProjectIds.Contains(ProjectId)`. Everything else narrows that. A
  project chosen in the query is checked for access first, as the current endpoint does.
- **Each clause becomes an `Expression<Func<Card, bool>>`**, built by its registry entry and
  combined with `AndAlso`, or with `OrElse` inside an `any` group. EF Core turns the result into
  parameterized SQL:
  - no SQL text is assembled anywhere;
  - a field key only ever selects a registry entry; it is never used as a column name;
  - an unknown key is a diagnostic (D2).
- **Plugin fields compile to `jsonb`.** Npgsql translates `JsonDocument` traversal
  (`PluginState.RootElement.GetProperty("triage").GetProperty("severity")`) into
  `"PluginState" -> 'triage' ->> 'severity'`, which is null for a missing key or a section that
  is not an object.
  - **Equality** compiles to `lower(...) = ANY(...)`, ignoring case as other names do.
    Containment (`@>`) would match case exactly.
  - **Ordering** of a select compiles to its option's rank, a `CASE` over the options.
  - **Numbers** compile to a guarded cast: a `CASE` casts only text in number form, so no stored
    value can make the query fail (D6).
  - **Days** compare as text, which is date order for text in ISO form, and only text in that
    form takes part.
  - **The in-memory provider** the test suite runs on evaluates queries in .NET, where
    `GetProperty` throws for a missing key. It is given methods that read the same values the SQL
    does, and the PostgreSQL tests run the translation itself.
- **The plugin gate applies per project.** A plugin-field clause only considers cards in projects
  where that plugin is enabled. Everywhere else the field counts as empty, so a search reveals
  nothing a disabled plugin's fields would not show.
- **Only declared fields are addressable.** Data a hook stores under keys it never declared stays
  out of reach.
- **Limits, so a search cannot become a denial of service:**
  - 30 clauses, 100 values per clause, and 200 characters of free text;
  - pages of up to 100;
  - a 5-second command timeout on the search query. A search that hits it fails with a "narrow
    this search" diagnostic, not a 500.
- **One compiler for everything.** `GET /cards/query` and the export's `Query` scope run on the
  new compiler. The new endpoint is `POST /api/v1/cards/search`, which takes either the text or
  the model.
  - **The response** carries the results, the total, the normalized model and any diagnostics.
  - **`CardQuery` stays** as a thin adapter until nothing uses it.

### D6. Plugin values are read as stored, never rewritten

Search changes nothing about how plugin data is written or kept. What a user typed into a
plugin's field, or a plugin's hook stored, stays exactly as it is. Search interprets the stored
string when it runs:

| Declared type | A comparison applies when the stored string | Otherwise |
| --- | --- | --- |
| `number` | reads as a number in invariant form (`12.5`) | The value matches by its text and `has:`, not `>` or `<` |
| `date` | reads as an ISO date (`2026-10-29`) | The same |
| `select` | is one of the options (any case) | Matches by its text; it has no rank, so no `>=` |
| `text` | - | - |

- **Typed values are read as leniently.** On `in`, a value that is not a number, a day or an
  option matches stored text that is exactly it, ignoring case: `triage.score:"12,5"` finds the
  odd value. A number also matches stored text that reads as the same number, so `12.5` finds
  `12.50`. A comparison needs a value of the type, or the search is refused.
- **A value a hook wrote as JSON other than text** reads as its JSON text, so a hook's `7` is the
  number 7.

- **Values entered through the card editor already read correctly.** The editor's inputs produce
  those shapes (Plugin fields, fact 1), so the lenient path only ever meets values that came in
  through the API or a hook.
- **Nothing is refused, normalized or migrated**, and no plugin sees a change in what it stores
  or reads. An odd value is still found by text, by equality and by `has:`. It just never counts
  as larger or smaller than anything.
- **A select option a plugin later renames** keeps matching by its old text. It is simply
  unordered until it is set again.

### D7. Free text

- **Bare words match what they always have.** Free text matches the title or a ref, as the
  search page always has. `description:`, `comment:` and `blockedReason:` search those fields
  by name; `comment:` is an `EXISTS` over the card's live comments. Widening bare words to the
  description and comments is phase 4.
- **No text index until one is needed.** A `LIKE '%term%'` match cannot use an ordinary index, so
  it reads every card in the projects being searched.
  - **At the sizes a planning tool reaches**, tens of thousands of cards, that takes
    milliseconds. The performance smoke test (Testing) is what would show it stops being true.
  - **If it ever does**, a trigram index (PostgreSQL's `pg_trgm` extension) on the title and
    description is the fix. It is not added up front because it is a database extension: one
    more thing an external database ([ChartDeployment](ChartDeployment.md)) has to allow, for a
    speed-up nobody needs yet.
- **Ranking is not planned.** Results sort by the chosen keys, not by relevance. If relevance
  ever matters, PostgreSQL full-text search (`tsvector` with the `simple` configuration, since
  the content can be in any language) is the next step, still without a new service.

### D8. Sorting and columns

- **Multiple sort keys** (`sort:-priority,due`), which is the `TODO` in `QueryAsync`. Any field
  marked sortable can be a key, plugin fields included: selects sort by option order, numbers
  numerically, dates as dates.
- **Empty values sort last in both directions**, as they do today.
- **The result table's columns are chosen by the user**, plugin fields included. `CardDto`
  already carries `PluginState`, so showing a plugin column needs no new request. Only declared,
  enabled fields are offered.
  - **The choice is kept per browser**, as the other view preferences are; the ref and title are
    always shown.
  - **Plugin fields have columns too**, listed under their plugin's name, in both searches. A
    column shows nothing for a card in a project where the plugin is off, as the search counts
    the field as empty there. Only the advanced search sorts by them.
  - **A header click sorts** by writing `sort:` into the search, so the sort is part of the link.

### D9. Saved searches

- **A new `SavedSearch` entity:** owner, name, optional project, query text, columns, sort,
  shared flag, and timestamps.
- **Stored as text, not as the model.** The text is readable, survives registry changes, and is
  re-parsed every time the search runs. If a saved search names a field that no longer exists,
  because a plugin was uninstalled, it shows a diagnostic rather than silently running without
  that clause.
- **Personal or shared with a project's members.** A shared search always runs as the person
  viewing it, with their access, never as its author.
- **Where they appear:**
  - in a sidebar on the search page;
  - in a "Filters" entry in a project's navigation;
  - as a scope in the export dialog.

  Later they can serve as board quick filters, and as subscriptions once notifications exist.

### D10. Other places that use the same query

These are later phases, but the model is designed for them now:

- **The board and planning filter box.** The same syntax narrows a board. The server returns the
  ids that match, and the page dims or hides the rest. Today those pages filter in the browser.
- **The browse pages.** "Open in search" turns a DataView page's filters into a query.
- **Plugins.** An `ICardSearch` service, and a `useCardSearch(query)` hook in the frontend SDK,
  let a plugin run a search. It runs under the plugin's identity, so it needs `workitems:read`
  and is bounded by the acting user ([PluginDataAccess](PluginDataAccess.md)).

### D11. Language

- **Keys, operators and keywords are stable English identifiers** (`assignee`, `is:open`, `me`).
  They are not translated, like identifiers in code, so a shared link and a saved search mean
  the same thing in every locale.
- **Everything around them is translated:** labels, help, chip text, diagnostics (by error code).
- **Values are data.** State and sprint names are what people typed, in whatever language they
  typed them.
- **Localized aliases for keys** (`asignado:` for `assignee:`) are possible later. They would
  only ever be accepted as input; the canonical text stays English.

## Plugins

- **`CardFieldDefinition` gains `Searchable`**, defaulting to true. A plugin sets it false for a
  field that is meaningless to filter on, such as free-form notes it would rather keep out of the
  builder's list.
- **`CardFieldDefinition` gains `OptionOrder`**, defaulting to `None`, for a select whose options
  are a scale (D4). Both are additive, and join the other search types in contract 3.4.0. Triage
  sets `HighestFirst` on its severity once it builds against 3.4.0; until then its severity is
  matched but not compared.
- **Field and contributor keys must be identifiers** (`[A-Za-z][A-Za-z0-9_]*`) to be addressable
  as `contributor.field`. A key that is not one is left out of search, with a startup warning,
  and so is a second field with a key already taken. The four Triage keys already qualify.
- **Not offered: plugin code inside the search.** An `ISearchFieldProvider` that let a plugin add
  operators or compile its own conditions would run plugin code inside every search, with core's
  database context. Declared fields cover the need without that. A plugin whose data lives in its
  own schema, such as Jenkins pipelines, can make a fact searchable by writing it to a declared
  field from a lifecycle hook.

## Testing

- **Parser.** Golden tests: text to model and back to the same canonical text, for every row in
  D2. Diagnostics are tested too, position and code.
- **Compiler, core fields.** Per field and operator, on the in-memory provider the suite already
  uses.
- **Compiler, against PostgreSQL.** The in-memory provider runs compiled expressions in .NET,
  so it cannot show whether PostgreSQL can translate them, and it has no `jsonb` at all.
  - **The same cases run against a real PostgreSQL, inside the existing test project**
    (`CardSearchPostgresTests`). They are gated on `AGP_TEST_POSTGRES`, a connection string,
    exactly as `PluginInstallerTests` is gated on `AGP_TEST_PLUGIN_FEED`.
  - **Locally, any PostgreSQL will do**, such as a throwaway container. Each run creates its own
    database, migrates it, and drops it afterwards.
  - **There is no separate project and no new service.** Every core-field and plugin-field
    case runs there.
- **Permissions:**
  - a project the caller cannot access never appears, through any field;
  - a disabled plugin's values never match;
  - an undeclared key is a diagnostic;
  - a shared saved search runs as the viewer.
- **Guards, in the house style:**
  - every registry field has an en-US label;
  - every operator a field lists actually compiles for it;
  - every key marked sortable sorts, on both providers;
  - every property a card stores is read by a search field, or is listed as not searchable with
    the reason, so a new property is decided on rather than forgotten. Each field names the
    property it reads (`CardSearchField.Due` reads `DueDate`), which is what lets the test see
    this.
- **Performance.** A seeded project of 100,000 cards, with the ten questions above run under a
  time budget as a smoke test.

## Sequencing

1. **The model and the compiler.** Built.
   - The filter model with its OR groups, the parser and its diagnostics, the core field registry,
     the compiler;
   - `POST /cards/search`, with `/cards/query` and export moved onto it;
   - multi-key sort.

   Server only, and reviewable on its own.
2. **The search page.** Built, beside the basic search. The query bar with autocomplete, chips,
   "any of" groups and text mode, chosen columns, and the query in the URL.
3. **Plugin fields.** Built. Registry entries from contributors, the `jsonb` compile with the
   gate and the lenient reading (D6), plugin-field cases for the PostgreSQL tests, `Searchable`
   in the SDK, and plugin columns.
4. **Free text.** Description and comments.
5. **Saved searches.** Personal and shared, in the project's navigation, and as an export scope.
6. **Later, each on demand:**
   - deeper grouping, if a real query ever needs it (D1);
   - history conditions from the audit trail, such as `changed:state` or `was:assignee:me`, read
     from `AuditEntries` (which already records every change with before and after values);
   - the board and planning filter box;
   - subscriptions.

## Decisions

Settled in review on 2026-10-29:

1. **The qualifier syntax** (D2), not a JQL-like language.
2. **OR groups from the start**, one level deep (D1, D2, D3), rather than added in a later phase.
3. **Plugin data is read as stored, never validated, normalized or migrated** (D6). What users
   give a plugin is theirs. Search interprets it leniently instead.
4. **Saved searches are personal or shared** with a project's members (D9).
5. **No text index up front** (D7). A trigram index is the fix if the performance smoke test ever
   shows it is needed.
6. **PostgreSQL-backed tests live in the existing test project**, gated on a connection string
   (Testing). No separate project.

## Considered and rejected

- **A JQL clone.** It means a grammar, precedence, functions and history operators, and a builder
  that cannot display most queries, for questions that do not need any of that. The model leaves
  room to add OR groups and history later, which are the parts of JQL that earn their keep.
- **SQL, or SQL fragments, from the user.** An injection surface and a permission bypass waiting
  to happen, and it would make the database schema a public contract.
- **OData `$filter` or GraphQL.** Both are standard, with tooling. Both expose the data model as
  the query surface, which makes every column a contract and makes per-project plugin gating and
  access rules awkward to express. And neither gives end users a syntax they would type.
- **An external search engine** (OpenSearch, Elasticsearch, Meilisearch). Another companion
  service to deploy, back up and keep in sync, and the permission filter would have to be
  re-implemented on its side. PostgreSQL covers the expected size, with a trigram index in reserve
  (D7).
  Revisit past a few million cards, or if fuzzy matching and ranking become requirements.
- **Filtering in the browser.** It is what the board does today. It cannot span projects, it
  loads every card to find a few, and it would have to understand plugin fields itself.
- **Translated keys.** A query or link would mean different things in different locales, and a
  saved search would break when its owner changed language.
- **Validating and normalizing plugin values on write.** It would make numeric and date
  comparisons exact for values that arrive through the API. But it changes what users and plugins
  store, adds a migration over existing data, and turns writes that succeed today into errors.
  The values that would benefit are rare: the card editor already writes standard shapes. Reading
  leniently (D6) gets the same results for those, and changes nothing.
- **A trigram index up front.** It needs a PostgreSQL extension, and would speed up a scan that
  takes milliseconds at a planning tool's size. It is the fix to reach for when a measurement says
  so (D7).
