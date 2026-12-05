import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { Trans, useTranslation } from "react-i18next";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  FormControlLabel,
  IconButton,
  Link,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Snackbar,
  Stack,
  Switch,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import {
  useAddMemberMutation,
  useDeleteProjectMutation,
  useGetMembersQuery,
  useGetProjectPluginSettingValuesQuery,
  useGetProjectPluginsQuery,
  useResetProjectPluginSettingValueMutation,
  useSetProjectPluginSettingValuesMutation,
  useSetProjectPluginSettingsMutation,
  useGetProjectQuery,
  useGetProjectKeyCheckQuery,
  useGetProjectsQuery,
  useGetUsersQuery,
  useGetWorkflowQuery,
  useGetCardTypesQuery,
  useAddWorkflowStateMutation,
  useDeleteWorkflowStateMutation,
  useRemoveMemberMutation,
  useUpdateMemberRoleMutation,
  useUpdateProjectMutation,
} from "../store/api";
import { CardType, ProjectRole, ProjectType, type ProjectPluginDto, type UserDto } from "../types";
import PluginSettingsForm from "../components/PluginSettingsForm";
import { projectTypeLabel } from "../labels";
import { offeredTypes } from "../quickAdd";
import { useDebounced } from "../hooks/useDebounced";
import { formatList } from "../format";
import UserAvatar from "../components/UserAvatar";
import ProgramChildrenManager from "../components/ProgramChildrenManager";
import BannerSettings from "../components/BannerSettings";
import CardTypesSettings from "../components/CardTypesSettings";
import { assignedKeyNotice, duplicateNameNotice, takenKeyNotice } from "../projectIdentity";
import ExportTasksDialog from "../components/transfer/ExportTasksDialog";
import ImportTasksDialog from "../components/transfer/ImportTasksDialog";
import SlotHost from "../components/SlotHost";
import { CoreSlots, type ProjectSettingsSlotContext } from "../plugin-sdk/coreSlots";
import { apiErrorMessage } from "../apiError";

const userLabel = (u: UserDto) =>
  u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

/** The feature switches. Each holds catalog keys, named labelKey and hintKey so that code still
 * reading `.label` stops compiling instead of showing a key. */
const FEATURES = [
  { key: "sprints", labelKey: "projectSettings.features.sprints", hintKey: "projectSettings.features.sprintsHint" },
  { key: "epics", labelKey: "projectSettings.features.epics", hintKey: "projectSettings.features.epicsHint" },
  { key: "storyPoints", labelKey: "projectSettings.features.storyPoints", hintKey: "projectSettings.features.storyPointsHint" },
  { key: "reports", labelKey: "projectSettings.features.reports", hintKey: "projectSettings.features.reportsHint" },
  { key: "gantt", labelKey: "projectSettings.features.gantt", hintKey: "projectSettings.features.ganttHint" },
  { key: "testPlans", labelKey: "projectSettings.features.testPlans", hintKey: "projectSettings.features.testPlansHint" },
  { key: "dependencies", labelKey: "projectSettings.features.dependencies", hintKey: "projectSettings.features.dependenciesHint" },
  { key: "hardWip", labelKey: "projectSettings.features.hardWip", hintKey: "projectSettings.features.hardWipHint" },
] as const;

export default function ProjectSettingsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project, isLoading } = useGetProjectQuery(projectId);
  const isAdmin = project?.myRole === ProjectRole.Admin;
  const isProgram = project?.type === ProjectType.Program;

  const { data: members = [] } = useGetMembersQuery(projectId, { skip: !isAdmin });

  const [addMember] = useAddMemberMutation();
  const [updateRole] = useUpdateMemberRoleMutation();
  const [removeMember] = useRemoveMemberMutation();
  const [updateProject, { isLoading: savingBehavior }] = useUpdateProjectMutation();
  const [deleteProject, { isLoading: deleting }] = useDeleteProjectMutation();
  const navigate = useNavigate();
  const { t } = useTranslation();

  const [tab, setTab] = useState(0);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [importing, setImporting] = useState(false);
  const [addUser, setAddUser] = useState<UserDto | null>(null);
  const [userSearch, setUserSearch] = useState("");
  const [addRole, setAddRole] = useState<ProjectRole>(ProjectRole.Member);

  // Server-side typeahead: the user table is filtered and capped on the API. When the input
  // still shows the picked user's label, search with "" so reopening lists the first matches.
  const userTerm = useDebounced(addUser && userSearch === userLabel(addUser) ? "" : userSearch);
  const { data: users = [] } = useGetUsersQuery(userTerm, { skip: !isAdmin });
  const [deleteBehavior, setDeleteBehavior] = useState("inherit"); // inherit | archive | delete
  const [closeBehavior, setCloseBehavior] = useState("inherit");
  const [visibility, setVisibility] = useState("public"); // public | members
  const [feat, setFeat] = useState({
    sprints: true,
    epics: true,
    storyPoints: true,
    reports: true,
    hardWip: false,
    gantt: true,
    testPlans: true,
    dependencies: true,
  });
  // Identity: the name, the key, and the description. Seeded from the project below.
  const [name, setName] = useState("");
  const [keyText, setKeyText] = useState("");
  const [description, setDescription] = useState("");
  // Plugin names this project turned off (a subset of the system-enabled plugins).
  const [pluginsOff, setPluginsOff] = useState<string[]>([]);
  const { data: projectPlugins = [] } = useGetProjectPluginsQuery(projectId, { skip: !isAdmin });
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  // Same feedback as the create dialog, from the same helpers, so the two cannot describe the same
  // situation differently. Renaming asks a slightly different question than naming: this project
  // is not a duplicate of itself, and its own key is not a collision.
  const debouncedKey = useDebounced(keyText, 300);
  const keyChanged = project != null && debouncedKey.trim().toUpperCase() !== project.key;
  const { data: keyCheck } = useGetProjectKeyCheckQuery(
    { key: debouncedKey, projectId },
    { skip: !isAdmin || !keyChanged || !debouncedKey.trim() },
  );
  const { data: allProjects = [] } = useGetProjectsQuery();
  const nameNotice = duplicateNameNotice(name, allProjects, projectId);
  const keyNotice = takenKeyNotice(keyCheck, keyChanged);

  useAdjustOnChange([project], () => {
    if (project) {
      setDeleteBehavior(
        project.archiveDeletedCards == null ? "inherit" : project.archiveDeletedCards ? "archive" : "delete",
      );
      setCloseBehavior(
        project.confirmDirectClose == null ? "inherit" : project.confirmDirectClose ? "ask" : "never",
      );
      setVisibility(project.isPublic ? "public" : "members");
      setFeat({
        sprints: project.enableSprints,
        epics: project.enableEpics,
        storyPoints: project.enableStoryPoints,
        reports: project.enableReports,
        hardWip: project.enforceWipLimits,
        gantt: project.enableGantt,
        testPlans: project.enableTestPlans,
        dependencies: project.enableDependencies,
      });
      setPluginsOff(project.disabledPlugins ?? []);
      setName(project.name);
      setKeyText(project.key);
      setDescription(project.description ?? "");
    }
  });

  // Save buttons enable only when something actually changed; after a save the refetched
  // project resets the form, so the button disabling again doubles as the "saved" signal.
  const identityDirty =
    project != null &&
    (name.trim() !== project.name ||
      keyText.trim().toUpperCase() !== project.key ||
      description !== (project.description ?? ""));
  const generalDirty =
    project != null &&
    (visibility !== (project.isPublic ? "public" : "members") ||
      deleteBehavior !==
        (project.archiveDeletedCards == null ? "inherit" : project.archiveDeletedCards ? "archive" : "delete") ||
      closeBehavior !==
        (project.confirmDirectClose == null ? "inherit" : project.confirmDirectClose ? "ask" : "never"));
  const featuresDirty =
    project != null &&
    (feat.sprints !== project.enableSprints ||
      feat.epics !== project.enableEpics ||
      feat.storyPoints !== project.enableStoryPoints ||
      feat.reports !== project.enableReports ||
      feat.hardWip !== project.enforceWipLimits ||
      feat.gantt !== project.enableGantt ||
      feat.testPlans !== project.enableTestPlans ||
      feat.dependencies !== project.enableDependencies ||
      pluginsOff.length !== (project.disabledPlugins ?? []).length ||
      pluginsOff.some((n) => !(project.disabledPlugins ?? []).includes(n)));

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(apiErrorMessage(e));
    }
  };

  const memberIds = new Set(members.map((m) => m.userId));
  const addableUsers = users.filter((u) => !memberIds.has(u.id));

  const saveFeatures = () =>
    run(async () => {
      if (!project) return;
      await updateProject({
        id: projectId,
        body: {
          name: project.name,
          description: project.description,
          type: project.type,
          archiveDeletedCards: project.archiveDeletedCards ?? null,
          confirmDirectClose: project.confirmDirectClose ?? null,
          enableSprints: feat.sprints,
          enableEpics: feat.epics,
          enableStoryPoints: feat.storyPoints,
          enableReports: feat.reports,
          enforceWipLimits: feat.hardWip,
          enableGantt: feat.gantt,
          enableTestPlans: feat.testPlans,
          enableDependencies: feat.dependencies,
          disabledPlugins: pluginsOff,
        },
      }).unwrap();
    });

  // The name, key and description. Separate from the behaviour save below because changing a key
  // is a different kind of act from flipping a toggle - it changes how every task here is
  // referenced - and it deserves its own button and its own confirmation.
  const saveIdentity = () =>
    run(async () => {
      if (!project) return;
      const result = await updateProject({
        id: projectId,
        body: {
          name: name.trim(),
          description: description || null,
          key: keyText.trim() || null,
          type: project.type,
        },
      }).unwrap();
      // Same race the create dialog has: a key can be taken while this page sits open, and the
      // server de-dupes rather than failing. Say so rather than letting the field quietly change.
      setNotice(assignedKeyNotice(keyText.trim() || null, result.key));
    });

  const saveBehavior = () =>
    run(async () => {
      if (!project) return;
      await updateProject({
        id: projectId,
        body: {
          name: project.name,
          description: project.description,
          type: project.type,
          archiveDeletedCards: deleteBehavior === "inherit" ? null : deleteBehavior === "archive",
          confirmDirectClose: closeBehavior === "inherit" ? null : closeBehavior === "ask",
          isPublic: visibility === "public",
        },
      }).unwrap();
    });


  if (isLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (!project) return <Typography>{t("projectSettings.notFound")}</Typography>;
  if (!isAdmin)
    return (
      <Alert severity="warning">
        {t("projectSettings.adminOnly")}{" "}
        <Link component={RouterLink} to={`/projects/${projectId}`}>
          {t("projectSettings.backToProject")}
        </Link>
      </Alert>
    );

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Typography variant="h4" sx={{
        mb: 1
      }}>
        {t("projectSettings.title", { name: project.name })}
      </Typography>

      <Tabs
        value={tab}
        onChange={(_, v) => setTab(v)}
        variant="scrollable"
        allowScrollButtonsMobile
        sx={{ borderBottom: 1, borderColor: "divider", mb: 3 }}
      >
        <Tab label={t("projectSettings.tabs.general")} />
        <Tab label={t("projectSettings.tabs.features")} />
        <Tab label={t("projectSettings.tabs.members")} />
        <Tab label={t("projectSettings.tabs.workflows")} />
        <Tab label={t("projectSettings.tabs.cardTypes")} />
        <Tab label={t("projectSettings.tabs.banners")} />
        <Tab label={t("projectSettings.tabs.transfer")} />
        <Tab label={t("projectSettings.tabs.danger")} />
      </Tabs>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* General: hierarchy, visibility, delete behavior */}
      {tab === 0 && (
        <Stack spacing={2} sx={{ maxWidth: 520 }}>
          {/* Parenting is managed by programs (a project can only be parented to a program,
              from the program side) - so this is a read-only notice, not a selector. */}
          {project.parentProjectId != null ? (
            <Alert severity="info" icon={<AccountBalanceIcon />}>
              <Trans
                i18nKey={isProgram ? "projectSettings.general.partOfProgramProgram" : "projectSettings.general.partOfProgramProject"}
                // The parent's name goes in as the tag's children, which React renders as text.
                components={{ parent: <strong>{project.parentProjectName ?? t("projectSettings.general.parentFallback")}</strong> }}
              />
            </Alert>
          ) : !isProgram ? (
            <Alert severity="info" variant="outlined">
              {t("projectSettings.general.noParent")}
            </Alert>
          ) : null}

          {isProgram && (
            <>
              <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />
              <ProgramChildrenManager programId={projectId} />
              <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />
            </>
          )}

          <TextField
            label={t("projectSettings.general.name")}
            value={name}
            onChange={(e) => setName(e.target.value)}
            required
            helperText={nameNotice ?? " "}
            slotProps={{ formHelperText: { sx: { color: nameNotice ? "warning.main" : undefined } } }}
          />

          <TextField
            label={t("projectSettings.general.key")}
            value={keyText}
            onChange={(e) => setKeyText(e.target.value.toUpperCase())}
            slotProps={{
              htmlInput: { maxLength: 6 },
              formHelperText: { sx: { color: keyNotice ? "warning.main" : undefined } },
            }}
            helperText={
              keyNotice ??
              (keyChanged
                ? t("projectSettings.general.keyChange", { newKey: keyText.trim() || "?", oldKey: project.key })
                : t("projectSettings.general.keyHint"))
            }
          />

          <TextField
            label={t("projectSettings.general.description")}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            multiline
          />

          <Box>
            <Button variant="contained" onClick={saveIdentity} disabled={!identityDirty || !name.trim() || savingBehavior}>
              {savingBehavior ? t("projectSettings.saving") : t("projectSettings.general.saveDetails")}
            </Button>
          </Box>

          <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />

          <TextField
            select
            label={t("projectSettings.general.visibility")}
            value={visibility}
            onChange={(e) => setVisibility(e.target.value)}
            helperText={t("projectSettings.general.visibilityHint")}
          >
            <MenuItem value="public">{t("projectSettings.general.visibilityPublic")}</MenuItem>
            <MenuItem value="members">{t("projectSettings.general.visibilityMembers")}</MenuItem>
          </TextField>

          <TextField
            select
            label={t("projectSettings.general.deleted")}
            value={deleteBehavior}
            onChange={(e) => setDeleteBehavior(e.target.value)}
            helperText={
              project.effectiveArchiveDeletedCards
                ? t("projectSettings.general.deletedEffectiveArchive")
                : t("projectSettings.general.deletedEffectiveDelete")
            }
          >
            <MenuItem value="inherit">{project.parentProjectId != null ? t("projectSettings.general.deletedInheritParent") : t("projectSettings.general.deletedInheritDefault")}</MenuItem>
            <MenuItem value="archive">{t("projectSettings.general.deletedArchive")}</MenuItem>
            <MenuItem value="delete">{t("projectSettings.general.deletedDelete")}</MenuItem>
          </TextField>

          <TextField
            select
            label={t("projectSettings.general.closing")}
            value={closeBehavior}
            onChange={(e) => setCloseBehavior(e.target.value)}
            helperText={
              project.effectiveConfirmDirectClose
                ? t("projectSettings.general.closingHintAsk")
                : t("projectSettings.general.closingHintDontAsk")
            }
          >
            <MenuItem value="inherit">{project.parentProjectId != null ? t("projectSettings.general.closingInheritParent") : t("projectSettings.general.closingInheritDefault")}</MenuItem>
            <MenuItem value="ask">{t("projectSettings.general.closingAsk")}</MenuItem>
            <MenuItem value="never">{t("projectSettings.general.closingNever")}</MenuItem>
          </TextField>

          <Box>
            <Button variant="contained" onClick={saveBehavior} disabled={!generalDirty || savingBehavior}>
              {savingBehavior ? t("projectSettings.saving") : t("common.save")}
            </Button>
          </Box>
        </Stack>
      )}

      {/* Features */}
      {tab === 1 && (
        <Box sx={{ maxWidth: 520 }}>
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 1
            }}>
            {t("projectSettings.features.intro", { type: projectTypeLabel(project.type) })}
          </Typography>

          <Stack spacing={0.5}>
            {FEATURES.map((f) => (
              <Box key={f.key}>
                <FormControlLabel
                  control={<Switch checked={feat[f.key]} onChange={(_, v) => setFeat({ ...feat, [f.key]: v })} />}
                  label={t(f.labelKey)}
                />
                <Typography
                  variant="caption"
                  sx={{
                    color: "text.secondary",
                    display: "block",
                    ml: 5.75,
                    mt: -1
                  }}>
                  {t(f.hintKey)}
                </Typography>
              </Box>
            ))}
          </Stack>

          {projectPlugins.length > 0 && (
            <Box sx={{
              mt: 3
            }}>
              <Typography variant="subtitle1">{t("projectSettings.features.integrations")}</Typography>
              <Typography
                variant="body2"
                sx={{
                  color: "text.secondary",
                  mb: 0.5
                }}>
                {t("projectSettings.features.integrationsIntro")}
              </Typography>
              <Stack spacing={1}>
                {projectPlugins.map((p) => (
                  <Box key={p.name}>
                    <FormControlLabel
                      control={
                        <Switch
                          checked={!pluginsOff.includes(p.name)}
                          onChange={(_, on) =>
                            setPluginsOff((prev) =>
                              on ? prev.filter((n) => n !== p.name) : [...prev, p.name],
                            )
                          }
                        />
                      }
                      label={p.name}
                    />
                    {/* Acting with no user is this project's own call - see below. */}
                    {p.requiresSystemActor && !pluginsOff.includes(p.name) && (
                      <UnattendedToggle projectId={projectId} plugin={p} />
                    )}
                    {!pluginsOff.includes(p.name) && (
                      <ProjectPluginSettings projectId={projectId} name={p.name} />
                    )}
                  </Box>
                ))}
              </Stack>
            </Box>
          )}

          {/* Named for what it saves, as "Save details" is: each plugin's settings form above has a
              Save of its own. */}
          <Box sx={{
            mt: 3
          }}>
            <Button variant="contained" onClick={saveFeatures} disabled={!featuresDirty || savingBehavior}>
              {savingBehavior ? t("projectSettings.saving") : t("projectSettings.features.save")}
            </Button>
          </Box>
        </Box>
      )}

      {/* Members & permissions */}
      {tab === 2 && (
        <Box>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t("projectSettings.members.columns.user")}</TableCell>
                <TableCell>{t("projectSettings.members.columns.email")}</TableCell>
                <TableCell>{t("projectSettings.members.columns.role")}</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {members.map((m) => (
                <TableRow key={m.userId}>
                  <TableCell>
                    <Stack direction="row" spacing={1} sx={{
                      alignItems: "center"
                    }}>
                      <UserAvatar name={m.displayName} imageUrl={m.profileImageUrl} size={26} tooltip={false} />
                      <span>{m.displayName}</span>
                    </Stack>
                  </TableCell>
                  <TableCell>{m.email}</TableCell>
                  <TableCell>
                    <TextField
                      select
                      size="small"
                      value={m.role}
                      onChange={(e) =>
                        run(() =>
                          updateRole({ projectId, userId: m.userId, role: Number(e.target.value) }).unwrap(),
                        )
                      }
                    >
                      <MenuItem value={ProjectRole.Member}>{t("projectSettings.members.roles.member")}</MenuItem>
                      <MenuItem value={ProjectRole.Admin}>{t("projectSettings.members.roles.admin")}</MenuItem>
                      <MenuItem value={ProjectRole.Observer}>{t("projectSettings.members.roles.observer")}</MenuItem>
                    </TextField>
                  </TableCell>
                  <TableCell align="right">
                    <IconButton onClick={() => run(() => removeMember({ projectId, userId: m.userId }).unwrap())} aria-label={t("projectSettings.members.remove")}>
                      <DeleteOutlineIcon />
                    </IconButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>

          <Typography variant="subtitle2" sx={{ mt: 3 }}>
            {t("projectSettings.members.add")}
          </Typography>
          <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{
            mt: 1
          }}>
            <Autocomplete
              size="small"
              sx={{ flex: 1, minWidth: 220 }}
              options={addableUsers}
              value={addUser}
              onChange={(_, v) => setAddUser(v)}
              inputValue={userSearch}
              onInputChange={(_, v) => setUserSearch(v)}
              filterOptions={(x) => x} // options are already filtered server-side
              getOptionLabel={userLabel}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              noOptionsText={t("projectSettings.members.noUsers")}
              renderOption={(props, u) => (
                <li {...props} key={u.id}>
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <UserAvatar name={userLabel(u)} imageUrl={u.profileImageUrl} size={26} tooltip={false} />
                    <Box>
                      <Typography variant="body2">{userLabel(u)}</Typography>
                      <Typography
                        variant="caption"
                        sx={{
                          color: "text.secondary",
                          display: "block"
                        }}>
                        {u.email}
                      </Typography>
                    </Box>
                  </Stack>
                </li>
              )}
              renderInput={(params) => <TextField {...params} label={t("projectSettings.members.user")} placeholder={t("projectSettings.members.userPlaceholder")} />}
            />
            <TextField
              select
              size="small"
              label={t("projectSettings.members.role")}
              value={addRole}
              onChange={(e) => setAddRole(Number(e.target.value))}
              sx={{ minWidth: 120 }}
            >
              <MenuItem value={ProjectRole.Member}>{t("projectSettings.members.roles.member")}</MenuItem>
              <MenuItem value={ProjectRole.Admin}>{t("projectSettings.members.roles.admin")}</MenuItem>
              <MenuItem value={ProjectRole.Observer}>{t("projectSettings.members.roles.observer")}</MenuItem>
            </TextField>
            <Button
              variant="contained"
              disabled={!addUser}
              onClick={() =>
                run(async () => {
                  if (!addUser) return;
                  await addMember({ projectId, body: { userId: addUser.id, role: addRole } }).unwrap();
                  setAddUser(null);
                  setUserSearch("");
                  setAddRole(ProjectRole.Member);
                })
              }
            >
              {t("common.add")}
            </Button>
          </Stack>
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              display: "block",
              mt: 1
            }}>
            {t("projectSettings.members.hint")}
          </Typography>
        </Box>
      )}

      {/* Workflows */}
      {tab === 3 && <WorkflowSettings projectId={projectId} onError={(m) => setError(m)} />}

      {/* Card types */}
      {tab === 4 && <CardTypesSettings projectId={projectId} onError={(m) => setError(m)} />}

      {/* Notices for people viewing THIS project, shown below the navigation bar and marked with
          the project key so a reader can tell them from instance-wide ones. The same
          component serves System settings; it only needs to be told the scope. */}
      {tab === 5 && <BannerSettings projectId={projectId} />}

      {/* Import & export: the whole project. The other two places that export - a planning
          bucket and a search - live where that set of work already is. */}
      {tab === 6 && (
        <Stack spacing={2} sx={{ maxWidth: 520 }}>
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            {t("projectSettings.transfer.intro")}
          </Typography>
          <Stack direction="row" spacing={1}>
            <Button variant="outlined" onClick={() => setExporting(true)}>
              {t("projectSettings.transfer.export")}
            </Button>
            <Button variant="outlined" onClick={() => setImporting(true)}>
              {t("projectSettings.transfer.import")}
            </Button>
          </Stack>
        </Stack>
      )}

      {exporting && (
        <ExportTasksDialog
          projectId={projectId}
          label={project.name}
          scope={{ kind: "project" }}
          onClose={() => setExporting(false)}
        />
      )}
      {importing && (
        <ImportTasksDialog
          projectId={projectId}
          projectLabel={`${project.name} (${project.key})`}
          onClose={() => setImporting(false)}
        />
      )}

      {/* Only ever set when the key saved is not the key that was typed - taken in the seconds
          this page sat open, which the check above cannot rule out. */}
      <Snackbar
        open={notice != null}
        autoHideDuration={6000}
        onClose={() => setNotice(null)}
        message={notice}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />

      {/* Danger zone */}
      {tab === 7 && (
        <Box sx={{ maxWidth: 520, border: 1, borderColor: "error.light", borderRadius: 1, p: 2 }}>
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 1.5
            }}>
            {t("projectSettings.danger.intro")}
          </Typography>
          {confirmDelete ? (
            <Stack
              direction="row"
              spacing={1}
              useFlexGap
              sx={{
                alignItems: "center",
                flexWrap: "wrap"
              }}>
              <Typography variant="body2" color="error">
                {t("projectSettings.danger.confirm", { name: project.name })}
              </Typography>
              <Button
                size="small"
                color="error"
                variant="contained"
                disabled={deleting}
                onClick={() =>
                  run(async () => {
                    await deleteProject(projectId).unwrap();
                    navigate("/");
                  })
                }
              >
                {t("common.delete")}
              </Button>
              <Button size="small" onClick={() => setConfirmDelete(false)}>
                {t("common.cancel")}
              </Button>
            </Stack>
          ) : (
            <Button
              color="error"
              variant="outlined"
              startIcon={<DeleteOutlineIcon />}
              onClick={() => setConfirmDelete(true)}
            >
              {t("projectSettings.danger.deleteProject")}
            </Button>
          )}
        </Box>
      )}

      <SlotHost<ProjectSettingsSlotContext>
        slot={CoreSlots.ProjectSettingsSection}
        context={{ projectId, canEdit: isAdmin }}
      />
    </Box>
  );
}

/**
 * Admin editor for the per-card-type workflows. "New" and "Closed" are built-in and
 * locked; intermediates can be added and removed. Removing a state never touches its
 * tasks - they surface in the board's orphan list until moved to a mapped state.
 */
function WorkflowSettings({ projectId, onError }: { projectId: number; onError: (message: string) => void }) {
  // The type whose workflow is shown: the one picked, or else the first the project offers.
  const [pickedType, setCardType] = useState<CardType | null>(null);
  const [newState, setNewState] = useState("");
  const { t } = useTranslation();

  // Types that carry a workflow: whatever this project can create, except markers, which have no
  // board workflow to configure.
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const workflowTypes = offeredTypes(cardTypes, project?.type ?? ProjectType.Kanban).filter((type) => !type.timelineMarker);
  const cardType = pickedType ?? workflowTypes[0]?.type ?? (0 as CardType);
  const { data: states = [] } = useGetWorkflowQuery({ projectId, cardType }, { skip: workflowTypes.length === 0 });
  const [addState] = useAddWorkflowStateMutation();
  const [deleteState] = useDeleteWorkflowStateMutation();

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (e) {
      onError(apiErrorMessage(e));
    }
  };

  const add = () =>
    run(async () => {
      if (!newState.trim()) return;
      await addState({ projectId, body: { cardType, name: newState.trim() } }).unwrap();
      setNewState("");
    });

  return (
    <Box sx={{ maxWidth: 520 }}>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("projectSettings.workflows.intro")}
      </Typography>

      <TextField
        select
        size="small"
        label={t("projectSettings.workflows.taskType")}
        value={cardType}
        onChange={(e) => setCardType(Number(e.target.value))}
        sx={{ minWidth: 160, mb: 1 }}
      >
        {workflowTypes.map((type) => (
          <MenuItem key={type.type} value={type.type}>
            {type.name}
          </MenuItem>
        ))}
      </TextField>

      <List dense>
        {states.map((s) => (
          <ListItem
            key={s.id}
            secondaryAction={
              s.isFixed ? undefined : (
                <IconButton edge="end" size="small" onClick={() => run(() => deleteState({ projectId, stateId: s.id }).unwrap())} aria-label={t("projectSettings.workflows.deleteState")}>
                  <DeleteOutlineIcon fontSize="small" />
                </IconButton>
              )
            }
          >
            <ListItemText
              primary={s.name}
              secondary={
                s.isFixed
                  ? s.name === "New"
                    ? t("projectSettings.workflows.fixedStart")
                    : t("projectSettings.workflows.fixedEnd")
                  : undefined
              }
            />
          </ListItem>
        ))}
      </List>

      <Stack direction="row" spacing={1}>
        <TextField
          size="small"
          fullWidth
          placeholder={t("projectSettings.workflows.addPlaceholder")}
          value={newState}
          onChange={(e) => setNewState(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") add();
          }}
        />
        <Button variant="contained" disabled={!newState.trim()} onClick={add}>
          {t("common.add")}
        </Button>
      </Stack>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          mt: 1
        }}>
        {t("projectSettings.workflows.deleteHint")}
      </Typography>
    </Box>
  );
}

/**
 * A plugin's project-scope settings.
 *
 * Saved immediately on its own, rather than joining this page's Save button: everything else here
 * is one project record written in a single request, while these are per-plugin rows with their
 * own endpoint and their own permission. Folding them in would mean one button whose failure modes
 * are "the project didn't save" and "one plugin's settings didn't save" at the same time.
 */
function ProjectPluginSettings({ projectId, name }: { projectId: number; name: string }) {
  const { data } = useGetProjectPluginSettingValuesQuery({ projectId, name });
  const [save, { isLoading: saving, error: saveError }] = useSetProjectPluginSettingValuesMutation();
  const [reset] = useResetProjectPluginSettingValueMutation();
  const { t } = useTranslation();

  const fields = data?.fields ?? [];
  if (fields.length === 0) {
    return null;
  }

  // A named group, so its Save is heard as this plugin's rather than as the page's.
  return (
    <Box role="group" aria-label={t("projectSettings.features.pluginSettings", { name })} sx={{ pl: 6, pb: 1 }}>
      <PluginSettingsForm
        namespace={data?.package}
        fields={fields}
        saving={saving}
        error={saveError ? t("plugins.form.saveFailed") : undefined}
        onSave={(values) => void save({ projectId, name, values })}
        onReset={(key) => void reset({ projectId, name, key })}
      />
    </Box>
  );
}

/**
 * Whether a plugin may act in THIS project with no user present (Specs/PluginDataAccess.md D1).
 *
 * Deliberately separate from the plugin's on/off switch, and off by default: enabling a plugin
 * says "I want its features here", which is bounded by whoever is using it. Letting it act
 * unattended removes that ceiling, so it is its own affirmative decision - and system approval
 * only says the plugin may do this somewhere, not that it may do it here.
 *
 * Saved immediately rather than with the Save button, because it is a permission rather than a
 * preference and shouldn't be ambiguous about whether it took effect.
 */
function UnattendedToggle({ projectId, plugin }: { projectId: number; plugin: ProjectPluginDto }) {
  const [save, { isLoading }] = useSetProjectPluginSettingsMutation();
  const { t } = useTranslation();

  return (
    <Box sx={{ pl: 4, pb: 0.5 }}>
      <FormControlLabel
        control={
          <Switch
            size="small"
            checked={plugin.systemActorAllowed}
            disabled={isLoading}
            onChange={(_, on) =>
              void save({
                projectId,
                name: plugin.name,
                withheldCapabilities: plugin.withheldCapabilities,
                systemActorAllowed: on,
              })
            }
          />
        }
        label={
          <Box>
            <Typography variant="body2">{t("projectSettings.features.unattended")}</Typography>
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {t("projectSettings.features.unattendedHint")}
              {plugin.effectiveCapabilities.length > 0 &&
                ` ${t("projectSettings.features.unattendedMay", { list: formatList(plugin.effectiveCapabilities) })}`}
            </Typography>
          </Box>
        }
      />
    </Box>
  );
}
