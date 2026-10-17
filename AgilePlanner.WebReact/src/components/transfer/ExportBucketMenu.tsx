import { useState } from "react";
import { IconButton, Menu, MenuItem, Tooltip } from "@mui/material";
import MoreHorizIcon from "@mui/icons-material/MoreHoriz";
import { useTranslation } from "react-i18next";
import type { ExportScope } from "../../taskTransfer";
import ExportTasksDialog from "./ExportTasksDialog";

interface Props {
  projectId: number;
  /** The bucket's own name, so the dialog says what is being exported. */
  label: string;
  scope: ExportScope;
}

/**
 * The overflow menu on a planning bucket, whose only item today is Export.
 *
 * A bucket - the backlog, one sprint, one epic - already means "this set of work", which is the
 * whole reason exporting never asks anyone to select tasks by hand (Specs/ImportExport.md). It is a
 * menu rather than a button because a bucket header is already crowded, and because this is where
 * the next bucket-wide action will want to live.
 */
export default function ExportBucketMenu({ projectId, label, scope }: Props) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { t } = useTranslation();
  const [exporting, setExporting] = useState(false);

  return (
    <>
      <Tooltip title={t("planning.bucket.moreActions", { name: label })}>
        <IconButton size="small" onClick={(e) => setAnchor(e.currentTarget)} aria-label={t("planning.bucket.actions")}>
          <MoreHorizIcon fontSize="inherit" />
        </IconButton>
      </Tooltip>
      <Menu anchorEl={anchor} open={anchor != null} onClose={() => setAnchor(null)}>
        <MenuItem
          onClick={() => {
            setAnchor(null);
            setExporting(true);
          }}
        >
          {t("planning.bucket.export")}
        </MenuItem>
      </Menu>
      {exporting && (
        <ExportTasksDialog
          projectId={projectId}
          label={label}
          scope={scope}
          onClose={() => setExporting(false)}
        />
      )}
    </>
  );
}
