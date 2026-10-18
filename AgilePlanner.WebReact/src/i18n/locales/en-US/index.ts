import archive from "./archive.json";
import banners from "./banners.json";
import board from "./board.json";
import cards from "./cards.json";
import common from "./common.json";
import dashboard from "./dashboard.json";
import epics from "./epics.json";
import errors from "./errors.json";
import planning from "./planning.json";
import plugins from "./plugins.json";
import programs from "./programs.json";
import projectSettings from "./projectSettings.json";
import projects from "./projects.json";
import references from "./references.json";
import reports from "./reports.json";
import requirements from "./requirements.json";
import search from "./search.json";
import settings from "./settings.json";
import shell from "./shell.json";
import sprints from "./sprints.json";
import systemSettings from "./systemSettings.json";
import testPlans from "./testPlans.json";
import timeline from "./timeline.json";
import transfer from "./transfer.json";
import welcome from "./welcome.json";

/**
 * The en-US catalog: one file per feature, each under its feature's name, so a key reads
 * `settings.profile.title` (Specs/Internationalization.md 5.2).
 *
 * One file per feature rather than one for everything, because phase 4 moves the interface a
 * feature at a time. Each step adds its own file here instead of editing one that every other open
 * branch is editing too. A translator gets the same unit of work.
 */
export const enUS = { archive, banners, board, cards, common, dashboard, epics, errors, planning, plugins, programs, projectSettings, projects, references, reports, requirements, search, settings, shell, sprints, systemSettings, testPlans, timeline, transfer, welcome };

/** The shape every locale's catalog has to match. `t` keys are typed against it. */
export type Catalog = typeof enUS;
