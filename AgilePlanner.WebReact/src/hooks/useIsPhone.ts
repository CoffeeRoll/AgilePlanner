import { useMediaQuery, type Theme } from "@mui/material";

/**
 * True on phone-width viewports (below the `sm` breakpoint, 600px), where a layout switches rather
 * than merely reflows (Specs/MobileLayout.md D1).
 *
 * One question, asked in one place, so every phone-only change reads the same answer. It is not
 * the drawer's question: the shell swaps its rail for a temporary drawer at `md`, which asks
 * whether there is room for a rail beside the content, and the planning page asks the same kind
 * of question for its columns. Those stay as they are.
 *
 * Everything that reads this keeps the desktop as it was (Specs/MobileLayout.md D11): the `false`
 * branch of each caller is the code that was there before.
 */
export function useIsPhone(): boolean {
  return useMediaQuery((theme: Theme) => theme.breakpoints.down("sm"));
}
