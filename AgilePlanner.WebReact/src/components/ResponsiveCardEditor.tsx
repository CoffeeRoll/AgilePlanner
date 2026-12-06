import { useEffect, useRef, type ComponentProps } from "react";
import { useNavigate } from "react-router-dom";
import CardEditorDialog from "./CardEditorDialog";
import { useIsPhone } from "../hooks/useIsPhone";
import { cardPath } from "../labels";

/**
 * A card opened from a list, a board or the graph: the editor dialog on a desktop, and the card's
 * own page on a phone (Specs/MobileLayout.md D4).
 *
 * The page already renders the same editor in its full form, its URL is stable, and Back returns
 * to where the card was opened. On a phone that beats squeezing the editor into a dialog. Callers
 * keep their selection state and pass it here exactly as they would to CardEditorDialog. On a phone
 * the selection is handed back through `onClose` as the page opens, so Back finds nothing open.
 *
 * Every caller's `readOnly` is "cannot edit this project", which the editor also works out for
 * itself from the card's project, so the page allows exactly what the dialog would have.
 *
 * Only for a card opened over a page. The card page itself, and a plugin that embeds the editor,
 * render CardEditorDialog directly.
 */
export default function ResponsiveCardEditor(props: ComponentProps<typeof CardEditorDialog>) {
  const isPhone = useIsPhone();
  const navigate = useNavigate();
  const { card, onClose } = props;
  const toPage = isPhone && card !== null;

  // The card already sent to its page. React's development double run of effects would otherwise
  // push the page twice, and Back would land on it again. Cleared when the selection is, so the
  // same card opens again later (QuickSearch stays mounted across pages).
  const sent = useRef<number | null>(null);
  useEffect(() => {
    if (!toPage || card === null) {
      sent.current = null;
      return;
    }
    if (sent.current === card.id) return;
    sent.current = card.id;
    onClose();
    navigate(cardPath(card));
  }, [toPage, card, onClose, navigate]);

  return toPage ? null : <CardEditorDialog {...props} />;
}
