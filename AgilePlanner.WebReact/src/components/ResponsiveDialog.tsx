import { Dialog, type DialogProps } from "@mui/material";
import { useIsPhone } from "../hooks/useIsPhone";

/**
 * A dialog that fills the screen on a phone (Specs/MobileLayout.md D4), and is the plain MUI
 * dialog everywhere else.
 *
 * The exception is a dialog sized `xs`: a confirmation or a one-field prompt. At 444px at most it
 * already fits a phone as a floating card, and a "Delete this?" that takes the whole screen reads
 * as a new page rather than a question. Everything larger becomes full screen, where a form gets
 * the whole width and its buttons stay on screen.
 *
 * A full-screen dialog pads itself by the safe-area insets, so an installed app keeps its title
 * clear of a notch and its buttons clear of the home indicator, and on a phone on its side, its
 * edges clear of the notch there. A caller's own `fullScreen` wins.
 */
export default function ResponsiveDialog({ sx, ...props }: DialogProps) {
  const isPhone = useIsPhone();
  const fill = isPhone && props.maxWidth !== "xs";
  return (
    <Dialog
      fullScreen={fill}
      {...props}
      sx={[
        {
          "& .MuiDialog-paperFullScreen": {
            pt: "env(safe-area-inset-top)",
            pb: "env(safe-area-inset-bottom)",
            pl: "env(safe-area-inset-left)",
            pr: "env(safe-area-inset-right)",
          },
        },
        ...(Array.isArray(sx) ? sx : [sx]),
      ]}
    />
  );
}
