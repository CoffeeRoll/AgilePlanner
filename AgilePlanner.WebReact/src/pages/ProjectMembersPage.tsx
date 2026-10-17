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
import { useGetMembersQuery, useGetMeQuery, useGetProjectQuery } from "../store/api";
import { ProjectRole, type ProjectMemberDto } from "../types";
import UserAvatar from "../components/UserAvatar";
import { useTranslation } from "react-i18next";

/** Role chip styling and a sort rank (admins first, then members, then observers). */
type RoleLabel = "projects.roles.admin" | "projects.roles.member" | "projects.roles.observer";

/** Role chip styling and a sort rank. The label is a catalog key, translated where it is shown. */
const ROLE_INFO: Record<ProjectRole, { label: RoleLabel; color: "primary" | "default" | "info"; rank: number }> = {
  [ProjectRole.Admin]: { label: "projects.roles.admin", color: "primary", rank: 0 },
  [ProjectRole.Member]: { label: "projects.roles.member", color: "default", rank: 1 },
  [ProjectRole.Observer]: { label: "projects.roles.observer", color: "info", rank: 2 },
};

const roleInfo = (role: ProjectRole) => ROLE_INFO[role] ?? { label: "projects.roles.member" as const, color: "default" as const, rank: 1 };

/**
 * The project's team directory: every member can see who else is on the project and reach
 * them by email. Read-only for everyone with access (member management stays on the admin
 * settings page).
 */
export default function ProjectMembersPage() {
  const projectId = Number(useParams().projectId);
  const { t } = useTranslation();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: me } = useGetMeQuery();
  const { data: members = [], isLoading, isError } = useGetMembersQuery(projectId, { skip: !projectId });
  // External-service handles, resolved live by email through the owning plugin's endpoint (we
  // supply the emails from the member list we already loaded). Refetch on mount AND on window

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
    }}>{t("common.loading")}</Typography>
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
          <Typography variant="h4">{t("projects.team.title")}</Typography>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {t("projects.team.subtitle", { name: project.name })}
          </Typography>
        </Box>
        {members.length > 0 && (
          <TextField
            size="small"
            placeholder={t("projects.team.search")}
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
            sx={{ minWidth: 240 }}
          />
        )}
      </Stack>

      {isError ? (
        <Alert severity="warning">{t("projects.team.noAccess")}</Alert>
      ) : isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : members.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>{t("projects.team.empty")}</Typography>
        </Paper>
      ) : shown.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("projects.team.noMatch", { filter })}</Typography>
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
              onCopyEmail={copyEmail}
            />
          ))}
        </Box>
      )}

      <Snackbar
        open={copied}
        autoHideDuration={2000}
        onClose={() => setCopied(false)}
        message={t("projects.team.copied")}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </Box>
  );
}

function MemberCard({
  member,
  isMe,
  onCopyEmail,
}: {
  member: ProjectMemberDto;
  isMe: boolean;
  onCopyEmail: (email: string) => void;
}) {
  const { t } = useTranslation();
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
            {isMe && <Chip size="small" variant="outlined" label={t("projects.team.you")} />}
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
        <Chip size="small" color={role.color} label={t(role.label)} />
      </Stack>

      <Divider sx={{ my: 1.5 }} />

      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <EmailIcon fontSize="small" color="action" />
        <MuiLink href={`mailto:${member.email}`} noWrap sx={{ flexGrow: 1, minWidth: 0 }} title={member.email}>
          {member.email}
        </MuiLink>
        <Tooltip title={t("projects.team.copyEmail")}>
          <IconButton size="small" onClick={() => onCopyEmail(member.email)}>
            <ContentCopyIcon fontSize="small" />
          </IconButton>
        </Tooltip>
      </Stack>

    </Paper>
  );
}
