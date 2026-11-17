import { Tooltip } from "@mui/material";
import KeyboardDoubleArrowUpIcon from "@mui/icons-material/KeyboardDoubleArrowUp";
import KeyboardArrowUpIcon from "@mui/icons-material/KeyboardArrowUp";
import DragHandleIcon from "@mui/icons-material/DragHandle";
import KeyboardArrowDownIcon from "@mui/icons-material/KeyboardArrowDown";
import KeyboardDoubleArrowDownIcon from "@mui/icons-material/KeyboardDoubleArrowDown";
import { useTranslation } from "react-i18next";
import { priorityLabel } from "../priorities";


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
