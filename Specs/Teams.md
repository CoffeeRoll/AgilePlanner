# Teams: focused areas in one project

> **Status:** Design - not built, decisions T1-T8 confirmed on 2026-12-08. Optional per project;
> a project that leaves it off sees no change. Builds on `SprintAndContainerPages.md`.

This spec is for a project worked by several teams. It covers:

- who plans which sprints;
- who owns which containers and work;
- pages that open on the reader's own team's work.

It also says when a program of projects (`Programs.md`) is the better fit.

## Summary

- **Teams are optional.** A project can turn them on.
  - A team is a name, a color and some of the project's members.
  - A person can be on more than one team.
- **A sprint can belong to a team.** Each team plans its own sprints. Several sprints can already
  run at once, so teams on different cadences need no new sprint rules.
- **A container or a work item can belong to a team.** An epic that spans teams belongs to none,
  and its features belong to different teams.
- **Pages open on the reader's teams.**
  - A chip in the header says so, with a count of what it hides.
  - One click shows everything.
  - Work with no team is always on the planning page, where it gets one. A board narrowed to a
    team leaves it out.
- **Teams are a lens, not a wall.** Nobody gains or loses access:
  - everyone in the project sees all of it;
  - everyone changes what their project role allows, as today.

## Teams or programs

The app can already split work: a program over several projects (`Programs.md`). Each team could
be a project.

| Question | One project per team, under a program | Teams in one project |
| --- | --- | --- |
| Backlog | One per team | One, shared |
| Moving work to another team | A move to another project: a new key and ref, through export and import | One field changes |
| An epic that spans teams | A program epic over an epic in each project, planned on the program timeline | One epic whose features belong to different teams |
| Who can see what | Each project's own members | Everyone in the project |
| Workflow, board columns, card types, settings | Each team its own | Shared |
| Reports across teams | Program reports: task counts, no points | The project's reports, filtered by team |

- **Programs fit** teams that run separate products, or that need their own process or privacy.
- **Teams fit** one product with one backlog worked by several squads, where work moves between
  them.
- **The two combine.** A program can hold projects, and some of those projects can have teams.

This spec builds teams for the second case, rather than stretching programs to cover it.

## What the code does today

| Need | Where | Today |
| --- | --- | --- |
| Several sprints at once | `SprintService.ActivateAsync` | Allowed: "Multiple sprints can be active at once; the project board unifies all of them" |
| A board per sprint | `Board.SprintId` | A sprint can have its own board and columns. The project board, with no sprint, shows every active sprint |
| Groups of people | `ProjectMember` | One role per member: Member, Admin or Observer. No groups |
| The word "Team" | `AppLayout.tsx`, `/projects/{id}/team`, `ProjectMembersPage.tsx` | The project's member directory is called "Team" |
| WIP limits | `BoardColumn.WipLimit`, `Project.EnforceWipLimits` | Counted over everything in the column |

## Goals

1. A project can define teams and put its members on them.
2. A sprint, a container or a work item can belong to a team.
3. These pages open on the reader's teams and show everything in one click:
   - planning;
   - the board;
   - sprints;
   - containers;
   - the timeline;
   - reports.
4. Teams are optional, and cost a project that does not use them nothing.

## Non-goals

- Permissions by team. A team cannot hide or lock anything.
- Workflows, card types or board columns per team. That is what separate projects are for.
- Capacity planning. See "Later".
- Teams across projects. A team belongs to one project.

## The model

```mermaid
classDiagram
    class Team {
        long Id
        long ProjectId
        string Name
        string Color
        int SortOrder
        bool IsArchived
    }
    class TeamMember {
        long TeamId
        Guid UserId
    }
    class Sprint {
        long? TeamId
    }
    class Card {
        long? TeamId
    }
    class Project {
        bool EnableTeams
    }
    Project "1" --> "0..*" Team
    Team "1" --> "0..*" TeamMember
    Sprint --> "0..1" Team
    Card --> "0..1" Team
```

### Rules

**Names**
- A team's name is unique in its project, ignoring case. It is up to 60 characters.

**Members**
- A team member must be a member of the project. Removing someone from the project removes them
  from its teams.
- A person can be on several teams, and a team can have nobody on it.

**Removing a team**
- A team that a sprint or a card points at is archived, not deleted (decision T7). An archived
  team leaves the pickers but keeps its sprints and cards labelled, so last quarter's reports
  still read right.
- A team that nothing points at can be deleted.

**Turning teams off**
- The project switch `EnableTeams` starts off, like the project's other switches.
- Turning teams off hides them everywhere and keeps every team and every label. Turning them on
  again brings them all back.

## Who owns what

| Thing | Belongs to | Default when created |
| --- | --- | --- |
| Sprint | One team, or none, which makes it the whole project's | The creator's team, if they are on exactly one. Otherwise the dialog asks |
| Container | One team, or none, which means it spans teams | Its parent container's team. Otherwise the creator's team, if they are on exactly one. Otherwise none |
| Work item | One team, or none | The team of the container it is created in, or of the sprint it is created into. Otherwise the creator's team, if they are on exactly one. Otherwise none |

### Defaults, not inheritance

A card's team is copied when the card is created. From then on it is the card's own.

- **Changing an epic's team does not rewrite what is inside it.** The editor offers "Also set it
  on the 14 items inside" as an explicit step.
- **Live inheritance would cost too much.** It would make an epic that spans teams impossible,
  and turn one edit into hundreds of writes.

### Planning into another team's sprint

Moving a card into a team's sprint fills in a missing team and never overwrites one (decision
T3):

- a card with no team dropped into Platform's sprint becomes Platform's;
- a card that is Mobile's stays Mobile's, and the sprint shows "2 items from other teams".

## Seeing your team's work

### The team chip

Each page in "Where it applies" gets one control in its header:

```
Planning                  Team: [ Platform v ]  38 more in other teams        Layout: [ Breakdown v ]

                          +--------------------------------+
                          | * My teams (Platform)          |
                          |   All teams                    |
                          |--------------------------------|
                          |   Platform                     |
                          |   Mobile                       |
                          |   Payments                     |
                          |   No team                      |
                          +--------------------------------+
```

- **Where it starts.** It opens on "My teams" for someone on a team in this project. Everyone else
  starts on "All teams": observers and people on no team see what they see today.
- **It is remembered** per project in `localStorage` (decision T5). Someone who picks "All teams"
  stays there.
- **The hidden count is always beside it,** so a filtered page never reads as an empty one.
- **A link opens its target whatever the chip says.** A card, a sprint or a container opens from
  its link even when the chip would hide it. The chip governs lists, not routes, as the status
  filter does in `SprintsPage.md`.
### Work with no team

New and captured work starts with no team, and planning is where it gets one (decision T6).

- **The planning page always shows it,** whatever the chip says: "My teams", one team or "All
  teams". The chip never hides it there, so it is not part of the hidden count.
- **A board narrowed to a team does not show it.** It appears under "All teams" or "No team".
- **Every other page includes it under "My teams".**

### Where it applies

| Page | What "My teams" shows |
| --- | --- |
| Planning | Backlog and sprint buckets: my teams' work, and always work with no team. Sprints column: my teams' sprints and the whole project's. Level columns: containers that are my teams', that have no team, or that hold my teams' work |
| Board | The project board: my teams' work in my teams' active sprints and the whole project's. Work with no team only under "All teams" or "No team". A sprint's own board is unchanged |
| Sprints | My teams' sprints and the whole project's. With "All teams": grouped by team, below |
| Containers | Containers that are my teams', or that hold my teams' work, with their ancestors as muted rows |
| Timeline | As on the Containers page |
| Reports | Velocity and burnup over my teams' sprints. The sprint picker lists only those |
| Search | Not filtered by default. A `team:` qualifier: `team:Platform`, `team:none`, `team:mine` |
| Dashboard | Unchanged. "Your work" is already personal |
| Dependencies | Unchanged in the first version |

### Sprints by team

With teams on and "All teams" chosen, the Sprints page groups by team:

- **Each team's sprints sit together.** Completed ones stay behind the status filter.
- **"New sprint" and "Plan several..." ask for a team**, defaulting to the creator's own, so each
  team sets its own cadence.

```
Sprints                                         Team: [ All teams v ]          [ New sprint v ]

Platform         Sprint 27    Active    Mar 3 - Mar 17     ======--  22/34 pts
                 Sprint 28    Planned   Mar 17 - Mar 31
Mobile           M-14         Active    Mar 6 - Mar 13     ===-----   9/20 pts
                 M-15         Planned   Mar 13 - Mar 20
Whole project    Hardening    Planned   Apr 1 - Apr 14
```

## Where a team is set

- **Card editor:** a Team field beside the assignee.
- **Cards:** on the board and the planning page, a card shows a small dot in its team's color,
  with the name on hover.
- **Sprint dialog:** a Team field.
- **Quick add and capture:** the defaults in "Who owns what".
- **Many cards at once:** "Set team..." beside "Move to..." on the Containers page and in a sprint's
  or a container's work list.
- **Assignees:** a card can be assigned to someone who is not on its team, with no warning. Teams
  borrow people.

## Managing teams

### The Teams tab

Project settings gets a Teams tab, for project admins, with:

- the Teams switch;
- adding, renaming, coloring and archiving teams;
- choosing each team's members from the project's members.

### The People page

The "Team" page (`/projects/{id}/team`) becomes "People" (decision T1).

- **It lists each person's teams**, and gains a team filter.
- **Its address changes** to `/projects/{id}/people`. The old address redirects.

### Joining and leaving

Members can join and leave teams themselves, as well as admins arranging them (decision T2). A
team decides only what someone's pages open on, so it needs no gatekeeper.

## Board and WIP limits

The project board shows several teams' sprints at once. A WIP limit counts what its column holds.
With the chip on "My teams", a column shows fewer cards than its limit counts.

Three ways to handle that (decision T4):

- **(a)** Count only what is shown.
- **(b)** Count everything, as today, and say so in the column header: "5/6 across teams".
- **(c)** WIP limits per team.

The first version takes (b):

- **A limit is a project rule today.** Under (b) it stays one.
- **A team that wants its own limits already has a way.** Its sprint's own board (`Board.SprintId`)
  has its own columns and limits.

## API and contract

```
GET    api/v1/projects/{id}/teams
POST   api/v1/projects/{id}/teams              { name, color?, memberIds[] }
PUT    api/v1/teams/{teamId}                   { name?, color?, sortOrder?, archived? }
PUT    api/v1/teams/{teamId}/members           { userIds[] }        project admins
POST   api/v1/teams/{teamId}/members/me        join
DELETE api/v1/teams/{teamId}/members/me        leave
DELETE api/v1/teams/{teamId}                   only when nothing points at it
```

### DTOs and the contract

- **New:** `TeamDto` and `SaveTeamDto`.
- **Added to existing DTOs:**
  - `TeamId` on `CardDto`, `CreateCardDto`, `UpdateCardDto`, `SprintDto` and `CreateSprintDto`;
  - `EnableTeams` on the project DTOs.
- **Additions only.** No member changes type, as the plugin contract requires. The contract's minor
  version moves, in both version files.

### Errors

The server checks that a card's team belongs to the card's project, and refuses an archived team
for a new assignment. The errors are coded:

- `teams.notInProject`
- `teams.archived`
- `teams.nameTaken`
- `teams.nameRequired`
- `teams.inUse`, for a delete

### Plugins

- **Plugins see `TeamId`** on cards and sprints, through the DTOs they already read.
- **A plugin SDK helper for the chip** (`useTeamFilter`) can come later.

### Audit, import and search

- **Audit:** a change to a card's or a sprint's team is recorded like any other field.
- **Export and import** (`ImportExport.md`): a card's team travels by name. On import, a name with
  no match in the target project is dropped, so the card arrives with no team, and the import
  summary says so.
- **Search** (`AdvancedSearch.md`): the `team:` qualifier is a server-side filter, like the others.

## Concerns

1. **A filtered page can look like missing work.** This is the main risk of opening on "My
   teams", and decisions T5 and T6 exist because of it. Four things guard against it:
   - the chip;
   - its hidden count;
   - work with no team, always on the planning page;
   - links that ignore the chip.
2. **Work with no team can pile up.** The planning page always shows it, and the planning and
   Containers pages show a "No team: 23" count to work down.
3. **It touches most pages.** Each of these gains a filter, and tests for it:
   - planning;
   - the board;
   - sprints;
   - containers;
   - the timeline;
   - reports;
   - search.

   The phases ship it a page at a time.
4. **The word "Team" is taken.** Renaming the member page (T1) moves a menu entry people know.
5. **Teams are not privacy.** If a team ever needs work that others cannot see, that team needs a
   project of its own. Saying so now keeps permissions out of this design.
6. **The plugin contract moves.** Card and sprint DTOs gain members. Plugins built against the old
   contract keep working, since these are additions, but the version moves.
7. **Program reports do not know teams.** They count per child project, so teams inside a
   program's projects do not show there until a later change.

## Phases

| # | Phase | Ships | Done when |
| --- | --- | --- | --- |
| 1 | Teams exist | The switch, the Teams tab, membership, joining and leaving, the People page | An admin creates two teams and puts people on them |
| 2 | Team on sprints and work | Team fields in the card editor and sprint dialog, defaults, the color dot, `team:` search, "Set team..." | A sprint and its work are Platform's, and a search finds them |
| 3 | The chip | The chip, opening on "My teams", on planning, the board, sprints and containers | Someone on Mobile opens planning on Mobile's sprints, with "38 more in other teams" beside the chip |
| 4 | Reports and timeline | The team filter on velocity, burnup and the timeline | Mobile's velocity is drawn from Mobile's sprints only |
| 5 | Sprints by team | Grouping on the Sprints page; "New sprint" and "Plan several..." per team | Each team sets up its own cadence from one page |

- **Phases 1 and 2 are useful without the chip.** Labels and search alone answer "whose is this".
- **Phase 5 needs `SprintAndContainerPages.md`** phases 2 and 3.

## Decisions

All eight were confirmed on 2026-12-08: T6 as written below, and the rest as recommended. The
sections above describe the confirmed choice.

| # | Decision | Options | Confirmed |
| --- | --- | --- | --- |
| T1 | The member page's name | (a) Rename "Team" to "People", and use "team" for this. (b) Keep "Team", and call this "Squads" or "Groups" | **(a)**. "Team" is the word people use for this |
| T2 | Who puts people on teams | (a) Admins, and members can join or leave themselves. (b) Project admins only | **(a)**. A team grants nothing, so it needs no gatekeeper |
| T3 | Planning a card into another team's sprint | (a) Fill a missing team, never overwrite one, and flag the rest. (b) Always take the sprint's team. (c) Refuse | **(a)**. No surprise writes, and nothing is lost |
| T4 | WIP limits on a board showing several teams | (a) Count only what is shown. (b) Count everything and say so. (c) Limits per team | **(b)** for the first version. A sprint's own board covers per-team limits |
| T5 | Remember the chip's choice | (a) Per project, in the browser. (b) Always open on "My teams" | **(a)**. Someone who wants everything should not ask every time |
| T6 | Where work with no team shows | (a) Always on the planning page, whatever the chip says; never on a board narrowed to a team; under "My teams" everywhere else. (b) Under "My teams" everywhere. (c) Only under "All teams" or "No team" | **(a)**. New work starts with no team and is given one while planning, so it must not vanish there. A team's board shows that team's work |
| T7 | Removing a team that is in use | (a) Archive it; delete only a team nothing points at. (b) Delete it, clearing its sprints and cards | **(a)**. Past sprints and reports keep their labels |
| T8 | Teams per card | (a) One. (b) Several | **(a)**. "Whose is this" has one answer. Shared work has no team, or sits in a container that spans teams |

## Considered and rejected

- **Teams as tags.** A tag has no members, so there is no "my team" and no sprint can belong to one.
  A typo would also make a new team.
- **Teams as swimlanes.** A swimlane belongs to one board, is placed by hand, and has no people. A
  team belongs to the project and has members.
- **Teams as a permission boundary.** Projects already are one, and everything in a project stays
  visible to everyone in it. Two boundaries would conflict.
- **A team inherited from the container.** See "Defaults, not inheritance".
- **One project per team as the only answer.** See "Teams or programs". It stays the answer for
  teams that need their own process or privacy.

## Later

- **Capacity** per team per sprint (people and days), with a warning while planning past it.
- **Program views grouped by team.**
- **WIP limits per team.**
- **A team's default planning layout.** `PlanningLayouts.md` P1 shares layouts with a project, and
  a team would be the next step.
