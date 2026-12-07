import { useMediaQuery } from "@mui/material";

/**
 * The media query for a phone, whichever way it is held (Specs/MobileLayout.md D1):
 *
 * - upright: a viewport below the `sm` breakpoint, 600px, whatever the pointer;
 * - on its side: a touch screen under 500px tall and under 960px wide.
 *
 * The second leaves out a desktop window made short (its pointer is a mouse), a tablet on its side
 * (taller than 500px), and a phone showing the desktop site, whose page is 980px wide.
 *
 * Styles that must agree with {@link useIsPhone} and cannot read it, the theme's, use this.
 */
export const PHONE_QUERY =
  "(max-width: 599.95px), (pointer: coarse) and (max-height: 499.95px) and (max-width: 959.95px)";

/**
 * The phone's top bar: 56px upright and 48px on its side, MUI's own heights for a phone's toolbar.
 * The second is what MUI gives a phone on its side below 600px; a wider one would get a desktop's
 * 64px, where height is what it has least of.
 */
export const PHONE_TOP_BAR = { upright: 56, onItsSide: 48 } as const;

/** Picks out a phone on its side, inside styles that already apply to a phone only. */
export const ON_ITS_SIDE = "@media (orientation: landscape)";

/**
 * True on a phone, upright or on its side ({@link PHONE_QUERY}), where a layout switches rather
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
  return useMediaQuery(PHONE_QUERY);
}
