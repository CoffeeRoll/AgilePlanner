import { Component, type ErrorInfo, type ReactNode } from "react";
import { slotContributions } from "../plugin-registry";

/**
 * Renders everything contributed to one extension point.
 *
 * One component rather than the same three lines at every render site, and - more importantly -
 * one place that isolates failures. A plugin's component throwing during render is not a plugin
 * problem for the user, it is a blank screen: an uncaught error in a React subtree unmounts
 * everything above it, so a broken third-party panel takes the whole board down with it.
 *
 * The backend already works this way. `EntityLifecycle` catches per hook so one broken plugin
 * cannot fail the operation or silence the next plugin; this is the same rule on the other tier.
 */
export default function SlotHost<TContext>({
  slot,
  context,
}: {
  slot: string;
  context: TContext;
}) {
  const entries = slotContributions<TContext>(slot);
  if (entries.length === 0) {
    return null;
  }

  return (
    <>
      {entries.map(({ key, Component: Contributed }) => (
        <SlotBoundary key={key} plugin={key} slot={slot}>
          <Contributed {...(context as TContext & object)} />
        </SlotBoundary>
      ))}
    </>
  );
}

interface BoundaryProps {
  plugin: string;
  slot: string;
  children: ReactNode;
}

/**
 * Contains one contributor's failure to that contributor.
 *
 * Renders nothing when its child throws. A visible error box was the alternative and is worse:
 * the person looking at the board did not install the plugin, cannot fix it, and the message would
 * only tell them that something they never asked for is broken. The console entry is for whoever
 * can act on it, and it names both the plugin and the slot, because "a component threw" in a
 * dynamically imported bundle is otherwise close to unattributable.
 */
class SlotBoundary extends Component<BoundaryProps, { failed: boolean }> {
  constructor(props: BoundaryProps) {
    super(props);
    this.state = { failed: false };
  }

  static getDerivedStateFromError() {
    return { failed: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error(
      `Plugin "${this.props.plugin}" threw while rendering slot "${this.props.slot}"; ` +
        "its contribution has been hidden.",
      error,
      info.componentStack,
    );
  }

  render() {
    return this.state.failed ? null : this.props.children;
  }
}
