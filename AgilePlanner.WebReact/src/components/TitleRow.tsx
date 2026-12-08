import type { ReactNode } from "react";
import { Stack, Typography } from "@mui/material";
import { useIsPhone } from "../hooks/useIsPhone";

/**
 * A page's title with its controls to the right, such as the Points/Tasks toggle
 * (Specs/MobileLayout.md D14). On a desktop the controls wrap below a title too long for the row,
 * as they always did (D11). On a phone they stay on the title's row and the title gives way, cut
 * short with an ellipsis, so the page does not start with two rows where one will do.
 */
export default function TitleRow({ title, children, mb = 1 }: { title: ReactNode; children: ReactNode; mb?: number }) {
  const isPhone = useIsPhone();
  return (
    <Stack
      direction="row"
      sx={{
        justifyContent: "space-between",
        alignItems: "center",
        mb,
        flexWrap: isPhone ? "nowrap" : "wrap",
        gap: 1
      }}>
      <Typography variant="h4" noWrap={isPhone} sx={isPhone ? { minWidth: 0 } : undefined}>
        {title}
      </Typography>
      {children}
    </Stack>
  );
}
