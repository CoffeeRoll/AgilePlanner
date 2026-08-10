import { Avatar, Tooltip } from "@mui/material";
import { initials } from "../labels";

interface Props {
  name?: string | null;
  imageUrl?: string | null;
  size?: number;
  tooltip?: boolean;
}

/** Hash the name to a hue so each user gets an arbitrary but stable color -
 * the same person looks the same on every card, list, and poker table. */
function avatarColor(name?: string | null): string | undefined {
  if (!name) return undefined;
  let hash = 0;
  for (let i = 0; i < name.length; i++) hash = (hash * 31 + name.charCodeAt(i)) | 0;
  // Fixed saturation/lightness keep every hue readable behind white initials.
  return `hsl(${Math.abs(hash) % 360}, 60%, 42%)`;
}

/** Renders a user's profile picture, falling back to their initials. */
export default function UserAvatar({ name, imageUrl, size = 24, tooltip = true }: Props) {
  const avatar = (
    <Avatar
      src={imageUrl ?? undefined}
      sx={{ width: size, height: size, fontSize: size * 0.42, bgcolor: avatarColor(name) ?? "primary.main" }}
    >
      {initials(name)}
    </Avatar>
  );
  return tooltip && name ? <Tooltip title={name}>{avatar}</Tooltip> : avatar;
}
