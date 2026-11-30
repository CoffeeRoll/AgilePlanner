import { Box, Chip, IconButton, Stack, Tooltip, Typography } from "@mui/material";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import ErrorOutlineIcon from "@mui/icons-material/ErrorOutlined";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import { Handle, Position, type NodeProps } from "@xyflow/react";
import { useTranslation } from "react-i18next";
import { NODE_HEIGHT, NODE_WIDTH } from "../../dependencies/layout";
import { seededName } from "../../labels";
import { readableText } from "../../cardColors";
import UserAvatar from "../UserAvatar";
import type { CardFlowNode } from "./flowTypes";

const handleSx = (visible: boolean) => ({
  width: 12,
  height: 12,
  visibility: visible ? ("visible" as const) : ("hidden" as const),
});

/**
 * One card on the dependency graph (Specs/DependencyGraph.md, "Nodes"): its type, ref and title,
 * when it is planned, and a problem count. A card outside the scope is dashed and muted, a done
 * one carries a check, and one dropped from the side list waits, dashed, for its first link.
 */
export default function CardNode({ data, selected }: NodeProps<CardFlowNode>) {
  const { t } = useTranslation();
  const { card, slot, problems, staged, dimmed, canLink } = data;
  const outside = !card.inScope;
  const typeName = seededName(card.typeName, card.typeNameKey);

  return (
    <Box
      data-card-id={card.id}
      sx={{
        width: NODE_WIDTH,
        minHeight: NODE_HEIGHT,
        boxSizing: "border-box",
        bgcolor: "background.paper",
        borderRadius: 1.5,
        border: 2,
        borderStyle: outside || staged ? "dashed" : "solid",
        borderColor: selected ? "primary.main" : staged ? "secondary.main" : problems > 0 ? "error.main" : "divider",
        borderLeft: `6px solid ${card.typeColor}`,
        boxShadow: selected ? 4 : 1,
        opacity: dimmed ? 0.3 : outside || card.isDone ? 0.7 : 1,
        px: 1,
        py: 0.75,
        cursor: "grab",
      }}
    >
      <Handle type="target" position={Position.Left} id="in" isConnectable={canLink} style={handleSx(canLink)} />
      <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", minWidth: 0 }}>
        <Chip
          size="small"
          label={typeName}
          sx={{ height: 18, fontSize: 11, bgcolor: card.typeColor, color: readableText(card.typeColor), maxWidth: 90 }}
        />
        <Typography variant="caption" sx={{ fontWeight: 600, whiteSpace: "nowrap" }}>
          {card.ref}
        </Typography>
        {outside && (
          <Typography variant="caption" sx={{ color: "text.secondary", fontStyle: "italic" }}>
            {t("dependencies.node.outside")}
          </Typography>
        )}
        <Box sx={{ flex: 1 }} />
        {card.isDone && (
          <CheckCircleIcon fontSize="small" color="success" titleAccess={t("dependencies.node.done")} />
        )}
        {problems > 0 && (
          <Tooltip title={t("dependencies.node.problems", { count: problems })}>
            <Stack direction="row" sx={{ alignItems: "center", color: "error.main" }}>
              <ErrorOutlineIcon sx={{ fontSize: 16 }} />
              <Typography variant="caption" sx={{ fontWeight: 700 }}>
                {problems}
              </Typography>
            </Stack>
          </Tooltip>
        )}
        <IconButton
          size="small"
          className="nodrag"
          sx={{ p: 0.25 }}
          aria-label={t("dependencies.node.menu", { ref: card.ref })}
          onClick={(e) => {
            e.stopPropagation();
            data.onMenu(card.id, e.currentTarget);
          }}
        >
          <MoreVertIcon sx={{ fontSize: 16 }} />
        </IconButton>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          mt: 0.25,
          lineHeight: 1.3,
          display: "-webkit-box",
          WebkitLineClamp: 2,
          WebkitBoxOrient: "vertical",
          overflow: "hidden",
          textDecoration: card.isDone ? "line-through" : undefined,
        }}
      >
        {card.title}
      </Typography>
      <Stack direction="row" spacing={0.75} sx={{ mt: 0.5, alignItems: "center", minWidth: 0 }}>
        <Typography variant="caption" sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>
          {slot}
        </Typography>
        {card.parentTitle && (
          <Typography variant="caption" noWrap sx={{ color: "text.secondary", minWidth: 0 }}>
            · {card.parentTitle}
          </Typography>
        )}
        <Box sx={{ flex: 1 }} />
        {card.hiddenLinks > 0 && (
          <Tooltip title={t("dependencies.node.moreHint")}>
            <Chip
              size="small"
              className="nodrag"
              label={t("dependencies.node.more", { count: card.hiddenLinks })}
              onClick={(e) => {
                e.stopPropagation();
                data.onOpenGraph(card.id);
              }}
              sx={{ height: 18, fontSize: 11 }}
            />
          </Tooltip>
        )}
        {card.storyPoints != null && (
          <Typography variant="caption" sx={{ color: "text.secondary" }}>
            {card.storyPoints}
          </Typography>
        )}
        {card.assignedUserName && <UserAvatar name={card.assignedUserName} size={18} tooltip />}
      </Stack>
      {staged && (
        <Typography variant="caption" sx={{ display: "block", color: "secondary.main", mt: 0.25 }}>
          {t("dependencies.node.staged")}
        </Typography>
      )}
      <Handle type="source" position={Position.Right} id="out" isConnectable={canLink} style={handleSx(canLink)} />
    </Box>
  );
}
