import { useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Chip,
  Divider,
  IconButton,
  Link as MuiLink,
  Paper,
  Snackbar,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import EmailIcon from "@mui/icons-material/Email";
import ForumIcon from "@mui/icons-material/Forum";
import { useGetMemberContactsQuery, useGetMembersQuery, useGetMeQuery, useGetProjectQuery } from "../store/api";
import { ProjectRole, type MemberContactDto, type ProjectMemberDto } from "../types";
import UserAvatar from "../components/UserAvatar";

/** Role chip styling and a sort rank (admins first, then members, then observers). */
const ROLE_INFO: Record<ProjectRole, { label: string; color: "primary" | "default" | "info"; rank: number }> = {
  [ProjectRole.Admin]: { label: "Admin", color: "primary", rank: 0 },
  [ProjectRole.Member]: { label: "Member", color: "default", rank: 1 },
  [ProjectRole.Observer]: { label: "Observer", color: "info", rank: 2 },
};

const roleInfo = (role: ProjectRole) => ROLE_INFO[role] ?? { label: "Member", color: "default" as const, rank: 1 };

/**
 * The project's team directory: every member can see who else is on the project and reach
 * them by email. Read-only for everyone with access (member management stays on the admin
 * settings page).
 */
export default function ProjectMembersPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: me } = useGetMeQuery();
  const { data: members = [], isLoading, isError } = useGetMembersQuery(projectId, { skip: !projectId });
  // External-service handles, resolved live by email through the owning plugin's endpoint (we
  // supply the emails from the member list we already loaded). Refetch on mount AND on window
  // focus so a rename on the service shows up without a manual reload.
  const memberEmails = useMemo(
    () => members.map((m) => m.email).filter((e) => e.length > 0).sort(),
    [members],
  );
  const { data: contacts = [] } = useGetMemberContactsQuery(
    { projectId, emails: memberEmails },
    {
      skip: !projectId || memberEmails.length === 0,
      refetchOnMountOrArgChange: true,
      refetchOnFocus: true,
    },
  );

  const contactsByEmail = useMemo(() => {
    const map = new Map<string, MemberContactDto[]>();
    for (const c of contacts) {
      const key = c.email.toLowerCase();
      map.set(key, [...(map.get(key) ?? []), c]);
    }
    return map;
  }, [contacts]);

  const [filter, setFilter] = useState("");
  const [copied, setCopied] = useState(false);

  const shown = useMemo(() => {
    const term = filter.trim().toLowerCase();
    return [...members]
      .filter(
        (m) =>
          term.length === 0 ||
          m.displayName.toLowerCase().includes(term) ||
          m.username.toLowerCase().includes(term) ||
          m.email.toLowerCase().includes(term),
      )
      // Admins first, then members, then observers; alphabetical within a role.
      .sort((a, b) => roleInfo(a.role).rank - roleInfo(b.role).rank || a.displayName.localeCompare(b.displayName));
  }, [members, filter]);

  const copyEmail = (email: string) => {
    void navigator.clipboard?.writeText(email);
    setCopied(true);
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  return (
    <Box>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: 1,
          mb: 2
        }}>
        <Box>
          <Typography variant="h4">Team</Typography>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            Everyone on {project.name}, and how to reach them.
          </Typography>
        </Box>
        {members.length > 0 && (
          <TextField
            size="small"
            placeholder="Search people…"
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
            sx={{ minWidth: 240 }}
          />
        )}
      </Stack>

      {isError ? (
        <Alert severity="warning">You need to be a member of this project to view its team.</Alert>
      ) : isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading…</Typography>
      ) : members.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>This project has no members yet.</Typography>
        </Paper>
      ) : shown.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>No one matches “{filter}”.</Typography>
      ) : (
        <Box
          sx={{
            display: "grid",
            gridTemplateColumns: { xs: "1fr", sm: "repeat(2, 1fr)", lg: "repeat(3, 1fr)" },
            gap: 2,
          }}
        >
          {shown.map((m) => (
            <MemberCard
              key={m.userId}
              member={m}
              isMe={m.userId === me?.id}
              contacts={contactsByEmail.get(m.email.toLowerCase()) ?? []}
              onCopyEmail={copyEmail}
            />
          ))}
        </Box>
      )}

      <Snackbar
        open={copied}
        autoHideDuration={2000}
        onClose={() => setCopied(false)}
        message="Email copied"
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </Box>
  );
}

function MemberCard({
  member,
  isMe,
  contacts,
  onCopyEmail,
}: {
  member: ProjectMemberDto;
  isMe: boolean;
  contacts: MemberContactDto[];
  onCopyEmail: (email: string) => void;
}) {
  const role = roleInfo(member.role);
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction="row" spacing={1.5} sx={{
        alignItems: "center"
      }}>
        <UserAvatar name={member.displayName} imageUrl={member.profileImageUrl} size={48} tooltip={false} />
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
          <Stack direction="row" spacing={1} sx={{
            alignItems: "center"
          }}>
            <Typography noWrap sx={{
              fontWeight: 600
            }}>
              {member.displayName}
            </Typography>
            {isMe && <Chip size="small" variant="outlined" label="You" />}
          </Stack>
          <Typography
            variant="caption"
            noWrap
            sx={{
              color: "text.secondary",
              display: "block"
            }}>
            @{member.username}
          </Typography>
        </Box>
        <Chip size="small" color={role.color} label={role.label} />
      </Stack>

      <Divider sx={{ my: 1.5 }} />

      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <EmailIcon fontSize="small" color="action" />
        <MuiLink href={`mailto:${member.email}`} noWrap sx={{ flexGrow: 1, minWidth: 0 }} title={member.email}>
          {member.email}
        </MuiLink>
        <Tooltip title="Copy email">
          <IconButton size="small" onClick={() => onCopyEmail(member.email)}>
            <ContentCopyIcon fontSize="small" />
          </IconButton>
        </Tooltip>
      </Stack>

      {/* Live handles on external services (Mattermost ...); a rename there updates here. */}
      {contacts.map((c) => (
        <Stack
          key={`${c.provider}-${c.handle}`}
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            mt: 1
          }}>
          <ForumIcon fontSize="small" color="action" />
          {c.url ? (
            <Tooltip title={`Message on ${c.providerName}`}>
              <MuiLink href={c.url} target="_blank" rel="noopener" noWrap sx={{ flexGrow: 1, minWidth: 0 }}>
                @{c.handle}
              </MuiLink>
            </Tooltip>
          ) : (
            <Typography variant="body2" noWrap sx={{ flexGrow: 1, minWidth: 0 }}>
              @{c.handle}
            </Typography>
          )}
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {c.providerName}
          </Typography>
        </Stack>
      ))}
    </Paper>
  );
}
