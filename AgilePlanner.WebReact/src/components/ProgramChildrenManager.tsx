import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  IconButton,
  List,
  ListItem,
  ListItemText,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import LinkOffIcon from "@mui/icons-material/LinkOff";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import {
  useAttachProgramChildMutation,
  useDetachProgramChildMutation,
  useGetProgramChildrenQuery,
  useGetProjectsQuery,
} from "../store/api";
import { ProjectRole, ProjectType, type ProjectDto } from "../types";
import { apiErrorMessage } from "../apiError";

/**
 * Add/remove a program's child projects and programs. Attaching requires the caller to be an
 * admin of BOTH sides - the candidate list is therefore projects the user administers that
 * aren't already parented and aren't this program itself.
 */
export default function ProgramChildrenManager({ programId }: { programId: number }) {
  const { data: children = [] } = useGetProgramChildrenQuery(programId);
  const { data: allProjects = [] } = useGetProjectsQuery();
  const [attach, { isLoading: attaching }] = useAttachProgramChildMutation();
  const [detach] = useDetachProgramChildMutation();
  const { t } = useTranslation();

  const [pick, setPick] = useState<ProjectDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  // Candidates: admin'd, unparented, not this program, and not a non-program parented already.
  const candidates = useMemo(
    () =>
      allProjects.filter(
        (p) => p.id !== programId && p.myRole === ProjectRole.Admin && p.parentProjectId == null,
      ),
    [allProjects, programId],
  );

  const add = async () => {
    if (!pick) return;
    setError(null);
    try {
      await attach({ programId, childProjectId: pick.id }).unwrap();
      setPick(null);
    } catch (e) {
      setError(apiErrorMessage(e, t("programs.children.addFailed")));
    }
  };

  const remove = async (childId: number) => {
    setError(null);
    try {
      await detach({ programId, childProjectId: childId }).unwrap();
    } catch (e) {
      setError(apiErrorMessage(e, t("programs.children.removeFailed")));
    }
  };

  return (
    <Box>
      <Typography variant="subtitle1" gutterBottom>
        {t("programs.children.title")}
      </Typography>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 1.5
        }}>
        {t("programs.children.intro")}
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 1.5 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {children.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {t("programs.children.none")}
        </Typography>
      ) : (
        <List dense disablePadding>
          {children.map((c) => (
            <ListItem
              key={c.id}
              disableGutters
              secondaryAction={
                <IconButton edge="end" size="small" title={t("programs.children.remove")} onClick={() => remove(c.id)}>
                  <LinkOffIcon fontSize="small" />
                </IconButton>
              }
            >
              <ListItemText
                primary={
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <Chip
                      size="small"
                      variant="outlined"
                      icon={c.type === ProjectType.Program ? <AccountBalanceIcon /> : undefined}
                      label={c.key}
                    />
                    <Typography variant="body2">{c.name}</Typography>
                    {c.type === ProjectType.Program && <Chip size="small" label={t("programs.children.program")} />}
                  </Stack>
                }
              />
            </ListItem>
          ))}
        </List>
      )}

      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          mt: 2
        }}>
        <Autocomplete
          size="small"
          sx={{ flex: 1 }}
          options={candidates}
          value={pick}
          onChange={(_, v) => setPick(v)}
          getOptionLabel={(p) => `${p.key} · ${p.name}`}
          isOptionEqualToValue={(o, v) => o.id === v.id}
          renderInput={(params) => <TextField {...params} label={t("programs.children.pick")} />}
          noOptionsText={t("programs.children.noOptions")}
        />
        <Button variant="contained" onClick={add} disabled={!pick || attaching}>
          {t("common.add")}
        </Button>
      </Stack>
    </Box>
  );
}
