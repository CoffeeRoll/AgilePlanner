import { Tooltip } from "@mui/material";
import KeyboardDoubleArrowUpIcon from "@mui/icons-material/KeyboardDoubleArrowUp";
import KeyboardArrowUpIcon from "@mui/icons-material/KeyboardArrowUp";
import DragHandleIcon from "@mui/icons-material/DragHandle";
import KeyboardArrowDownIcon from "@mui/icons-material/KeyboardArrowDown";
import KeyboardDoubleArrowDownIcon from "@mui/icons-material/KeyboardDoubleArrowDown";
import { useTranslation } from "react-i18next";
import { i18n } from "../i18n";

/**
 * Priorities, highest first. Each holds a catalog key, not text: priorityLabel() gives the text.
 * Named labelKey so that code still reading `.label` stops compiling instead of showing a key.
 */
export const PRIORITIES = [
  { value: 5, labelKey: "cards.priority.veryHigh" },
  { value: 4, labelKey: "cards.priority.high" },
  { value: 3, labelKey: "cards.priority.medium" },
  { value: 2, labelKey: "cards.priority.low" },
  { value: 1, labelKey: "cards.priority.veryLow" },
] as const;

export function priorityLabel(value?: number | null): string | null {
  const priority = PRIORITIES.find((p) => p.value === value);
  return priority ? i18n.t(priority.labelKey) : null;
}

/** Jira-style priority arrow, colored by severity. */
export default function PriorityIcon({ value, size = 18 }: { value?: number | null; size?: number }) {
  const { t } = useTranslation();
  if (value == null) return null;
  const sx = { fontSize: size, verticalAlign: "middle" };
  const icon =
    value >= 5 ? (
      <KeyboardDoubleArrowUpIcon sx={{ ...sx, color: "#C62828" }} />
    ) : value === 4 ? (
      <KeyboardArrowUpIcon sx={{ ...sx, color: "#EF6C00" }} />
    ) : value === 3 ? (
      <DragHandleIcon sx={{ ...sx, color: "#F9A825" }} />
    ) : value === 2 ? (
      <KeyboardArrowDownIcon sx={{ ...sx, color: "#1B6EC2" }} />
    ) : (
      <KeyboardDoubleArrowDownIcon sx={{ ...sx, color: "#546E7A" }} />
    );
  return <Tooltip title={t("cards.priority.tooltip", { label: priorityLabel(value) })}>{icon}</Tooltip>;
}
