# Programs Feature Spec

> **Status:** Implemented

## Purpose
This feature aims to bring enterprise level program management to AgilePlanner. The basic premise is that in addition to creating normal projects, there will be an option to create a Program instead. 

A program differs from a project in that this is purely a planning and visibility environment. Programs will be able to have child projects and view their progress on a comprehensive dashboard. 

Projects that are under a Program will have some additional restrictions put on them so that planned work will be guided by the vision of the Program. 

## Program Features
### Child Projects / Programs
1. Each Program will have the ability to add other programs and projects as children. 
2. Programs and Projects may only have one parent. 
3. Projects can only be parented to a Program. 
4. Programs can be parented to other Programs. 

### Program Planning
1. Programs will have access to a limited set of planning tools
    1. A new "Program Epic" type will be creatable only within Programs
    2. A Gantt-style timeline editor for planning "Program Epics" (shared with the project timeline editor)
    3. A new "Milestone" Type will be plannable and visible on the timeline as a single date. Milestones render as diamonds on a dedicated lane pinned under the date header, so they are always visible without scrolling. Milestones are available in BOTH programs and regular projects.
    4. Milestones never appear in the backlog or on boards — they live on the timeline. They may be linked to an Epic, and carry a color, description, links, references, and a workflow status so they can be completed (completed milestones render green).
    5. On a program timeline, the milestone lane can expand to one row per child project, showing each project's milestones. It starts collapsed, as do the Program Epic groups.
2. The Program timeline will be the "master" timeline for all projects under it
3. Programs that are under other Programs may parent their "Program Epic" items to a "Program Epic" owned by the parent (optional — see Timeline Planning rule 1)
4. When parented, a "Program Epic" item's Start / Due dates must fall within that of the parent "Program Epic"
5. The Program timeline editor will be able to set the start and due dates of the epics in the child projects.
6. Task types other than epics and milestones will not display on the timeline editor for programs.
7. Each Program Epic offers a bulk "assign child epics" dialog (checkbox list of every child-project epic) so large programs are not assigned one epic at a time. Assignment never moves existing dates; undated epics inherit the Program Epic's window.

### Program Timeline
The program timeline will be the main editor for Programs. 

### Behind-schedule indicators
Any item that is past its due date and not complete — epics, Program Epics, tasks, and milestones — is highlighted on the timeline (red ring on bars, red-ringed diamonds, "OVERDUE" in the row caption) so it stands out and can get attention.

### Program Dashboard
1. The dashboard for a Program will display a Gannt-style timeline editor. Progress of each "Program Epic" will be tied to the progress of each child epic by tasks completed. Story points will not be considered at the Program level. 

### Program Reports
1. Programs have a Reports page showing one health row per child project (aggregated over that child's whole subtree): task progress, epic and milestone completion counts, overdue counts, and the next upcoming milestone — so anything behind schedule is visible at a glance.

## Project Changes when under a Program

### Timeline Planning
1. Each Epic MAY be parented to a "Program Epic" — unparented epics are allowed and stay fully usable (visible on both timelines, schedulable). The schedule constraints below apply only while a parent is set.
2. Start / Due dates cannot fall outside the range of the parent "Program Epic"
3. Start / Due dates will default to that of the parent "Program Epic"

### Parented Projects
1. Projects cannot select their own parents. This option should be removed from the project settings menu and replaced with a notice that the project is parented if applicable. 

## User Configuration
Two new user permissions will need to be implemented. 
1. PROJECT_CREATOR
2. PROGRAM_CREATOR

These will determine what users have access to creating. 

Only users with the PROJECT_CREATOR permission will be able to create projects.

Only users with the PROGRAM_CREATOR permission will be able to create programs.

System admins will be able to assign permissions via the system settings menu in a users tab.

## Misc UI updates

The default landing page for the app will need to be updated to account for the new permissions. Only show the create project button for users with the appropriate permission. 
Show a new button to create a program for users with that permission. 