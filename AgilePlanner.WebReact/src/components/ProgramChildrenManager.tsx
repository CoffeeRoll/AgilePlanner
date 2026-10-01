import { useMemo, useState } from "react";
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
      setError((e as { data?: string })?.data || "Couldn't add that project.");
    }
  };

  const remove = async (childId: number) => {
    setError(null);
    try {
      await detach({ programId, childProjectId: childId }).unwrap();
    } catch (e) {
      setError((e as { data?: string })?.data || "Couldn't remove it.");
    }
  };

  return (
    <Box>
      <Typography variant="subtitle1" gutterBottom>
        Child projects & programs
      </Typography>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 1.5
        }}>
        Projects under this program follow its plan: their epics parent to Program Epics with dates
        inside range. You can only add projects you administer.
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
          No children yet.
        </Typography>
      ) : (
        <List dense disablePadding>
          {children.map((c) => (
            <ListItem
              key={c.id}
              disableGutters
              secondaryAction={
                <IconButton edge="end" size="small" title="Remove from program" onClick={() => remove(c.id)}>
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
                    {c.type === ProjectType.Program && <Chip size="small" label="Program" />}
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
          getOptionLabel={(p) => `${p.key} | ${p.name}`}
          isOptionEqualToValue={(o, v) => o.id === v.id}
          renderInput={(params) => <TextField {...params} label="Add a project or program you administer" />}
          noOptionsText="No eligible projects (must be an admin, and not already parented)"
        />
        <Button variant="contained" onClick={add} disabled={!pick || attaching}>
          Add
        </Button>
      </Stack>
    </Box>
  );
}
