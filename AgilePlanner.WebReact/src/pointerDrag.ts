import { flushSync } from "react-dom";

/**
 * Dragging by pointer, for a mouse, a pen and a finger alike (Specs/MobileLayout.md D6, phase 7).
 *
 * The browser's own drag (`draggable`) never starts from a touch on most phones, so the board and
 * the planning page could not be dragged there. This replaces it for the cards and rows of those
 * two pages, on every device (D11): a mouse or a pen lifts what it presses once it moves a few
 * pixels, as before, and a finger lifts it by resting on it, so a finger that moves at once still
 * scrolls the page.
 *
 * The drop targets are left as they were. While something is lifted, this dispatches the events
 * the browser's drag dispatched - dragover to whatever is under the pointer, dragleave when that
 * changes, and drop where it is let go if the last dragover was accepted - so each target's
 * highlight, insertion gap and drop are the code they were, and a desktop behaves as it did.
 * Each dispatch is flushed, so a handler always reads the state the previous one set, however
 * fast the pointer moved. What the browser's drag did besides is done here too: a copy of the
 * element follows the pointer, a scroll box scrolls when the pointer nears its edge, Escape puts
 * the element back, and the click that would follow the release is swallowed.
 */

/** How far a pressed mouse or pen moves before what it pressed lifts, as the browser's drag did. */
export const MOUSE_SLOP = 4;
/**
 * How long a finger rests before what it holds lifts. Shorter than a platform long press, so the
 * lift comes before Android would open the context menu.
 */
export const LIFT_DELAY_MS = 350;
/** How far a resting finger may wander before the touch counts as a scroll instead. */
export const TOUCH_SLOP = 10;
/** How near an edge of a scroll box the pointer comes before the box scrolls. */
export const EDGE = 48;
/** The most an edge scrolls in a frame, at the edge itself. */
export const MAX_SCROLL_STEP = 18;

export interface DragSource {
  /** The element lifted: what a drop handler will read as being dragged. */
  onStart: () => void;
  /** The drag ended, dropped or not, as dragend did. */
  onEnd: () => void;
}

/** Whether a pointer that moved by `dx`, `dy` has gone further than `slop`. */
export const movedPast = (dx: number, dy: number, slop: number): boolean => dx * dx + dy * dy > slop * slop;

/**
 * How far to scroll a box along one axis for a pointer at `at`, where the box shows `start` to
 * `end` of that axis: negative toward the start, positive toward the end, and zero away from both
 * edges. Faster the nearer the edge. A small box keeps a still middle by narrowing the zones.
 */
export function edgeScroll(at: number, start: number, end: number, edge = EDGE, max = MAX_SCROLL_STEP): number {
  const zone = Math.min(edge, (end - start) / 4);
  if (zone <= 0) return 0;
  if (at < start + zone) return -Math.ceil(max * (1 - Math.max(0, at - start) / zone));
  if (at > end - zone) return Math.ceil(max * (1 - Math.max(0, end - at) / zone));
  return 0;
}

/**
 * Whether a pointer at `x`, `y` is near enough a box to scroll it along `axis`: inside it, or past
 * the edge it scrolls toward by less than `edge`, while level with it on the other axis. A phone's
 * board ends a margin short of the screen's edge, where a finger pushing it along will be.
 */
export function reaches(
  x: number,
  y: number,
  rect: { left: number; top: number; right: number; bottom: number },
  axis: "x" | "y",
  edge = EDGE,
): boolean {
  return axis === "x"
    ? y >= rect.top && y <= rect.bottom && x >= rect.left - edge && x <= rect.right + edge
    : x >= rect.left && x <= rect.right && y >= rect.top - edge && y <= rect.bottom + edge;
}

/**
 * Props that make an element draggable by pointer: spread them onto it. `enabled` false gives
 * none, as `draggable={false}` did.
 */
export function dragSource(enabled: boolean, source: DragSource) {
  if (!enabled) return {};
  return {
    "data-drag-source": "",
    ref: (el: HTMLElement | null) => {
      if (!el) return;
      sources.set(el, source);
      // The handlers are the same functions for every element, so a ref called again for the
      // same element adds nothing twice.
      el.addEventListener("pointerdown", onPointerDown);
      el.addEventListener("touchmove", holdStill, { passive: false });
      el.addEventListener("dragstart", preventDefault);
      return () => {
        el.removeEventListener("pointerdown", onPointerDown);
        el.removeEventListener("touchmove", holdStill);
        el.removeEventListener("dragstart", preventDefault);
      };
    },
  };
}

interface Gesture {
  el: HTMLElement;
  pointerId: number;
  touch: boolean;
  startX: number;
  startY: number;
  x: number;
  y: number;
  lifted: boolean;
  timer?: number;
  frame?: number;
  ghost?: HTMLElement;
  offsetX: number;
  offsetY: number;
  /** The element under the pointer at the last dispatch. */
  over: Element | null;
  /** Whether that element's dragover was accepted, which is what lets a drop happen. */
  accepts: boolean;
}

const sources = new WeakMap<HTMLElement, DragSource>();
let gesture: Gesture | null = null;

function preventDefault(e: Event) {
  // An avatar's image would start the browser's own drag, which would end this one.
  e.preventDefault();
}

/**
 * A lifted element must not scroll the page under the finger. `touch-action` cannot do it: the
 * browser reads that when the touch starts, before anyone knows whether it is a scroll or a lift.
 * So the touch's moves are cancelled instead, which takes a listener that is not passive, on the
 * element the touch started on, there before the touch began.
 */
function holdStill(e: TouchEvent) {
  if (gesture?.lifted && e.cancelable) e.preventDefault();
}

function onPointerDown(e: PointerEvent) {
  if (gesture || !e.isPrimary) return;
  if (e.pointerType === "mouse" && e.button !== 0) return;
  // Pressing in a field is for typing in it.
  if (e.target instanceof Element && e.target.closest("input, textarea, select, [contenteditable='true']")) return;
  const el = e.currentTarget as HTMLElement;
  if (!sources.has(el)) return;
  gesture = {
    el,
    pointerId: e.pointerId,
    touch: e.pointerType === "touch",
    startX: e.clientX,
    startY: e.clientY,
    x: e.clientX,
    y: e.clientY,
    lifted: false,
    offsetX: 0,
    offsetY: 0,
    over: null,
    accepts: false,
  };
  window.addEventListener("pointermove", onPointerMove);
  window.addEventListener("pointerup", onPointerUp);
  window.addEventListener("pointercancel", onPointerCancel);
  window.addEventListener("keydown", onKeyDown, true);
  window.addEventListener("contextmenu", onContextMenu, true);
  if (gesture.touch) gesture.timer = window.setTimeout(lift, LIFT_DELAY_MS);
}

function onPointerMove(e: PointerEvent) {
  const g = gesture;
  if (!g || e.pointerId !== g.pointerId) return;
  g.x = e.clientX;
  g.y = e.clientY;
  if (!g.lifted) {
    const dx = g.x - g.startX;
    const dy = g.y - g.startY;
    // A finger that moves before it has rested is scrolling; a mouse that moves is dragging.
    if (g.touch) {
      if (movedPast(dx, dy, TOUCH_SLOP)) stop();
    } else if (movedPast(dx, dy, MOUSE_SLOP)) {
      lift();
    }
    return;
  }
  placeGhost(g);
  schedule(g);
}

function onPointerUp(e: PointerEvent) {
  const g = gesture;
  if (!g || e.pointerId !== g.pointerId) return;
  // Not lifted: a click or a tap, which the element's own handlers have.
  if (!g.lifted) {
    stop();
    return;
  }
  g.x = e.clientX;
  g.y = e.clientY;
  // Where it was let go, not where the last frame saw it.
  hover(g);
  if (g.over) {
    if (g.accepts) dispatch(g, g.over, "drop", null);
    else dispatch(g, g.over, "dragleave", null);
  }
  swallowClick();
  finish(g);
}

function onPointerCancel(e: PointerEvent) {
  const g = gesture;
  if (!g || e.pointerId !== g.pointerId) return;
  cancel(g);
}

function onKeyDown(e: KeyboardEvent) {
  const g = gesture;
  if (!g?.lifted || e.key !== "Escape") return;
  e.preventDefault();
  e.stopPropagation();
  cancel(g);
  // The button is still down, and its release would click whatever is under it.
  swallowRelease(g.pointerId);
}

function onContextMenu(e: MouseEvent) {
  const g = gesture;
  if (!g) return;
  if (g.lifted) {
    // A long press on Android opens the context menu; once the element is lifted it is a drag.
    e.preventDefault();
    e.stopPropagation();
  } else {
    // The menu came first, so the press was for the menu.
    stop();
  }
}

/** The pointer has pressed long enough, or moved far enough: lift the element. */
function lift() {
  const g = gesture;
  if (!g || g.lifted) return;
  window.clearTimeout(g.timer);
  g.lifted = true;
  const rect = g.el.getBoundingClientRect();
  g.offsetX = g.startX - rect.left;
  g.offsetY = g.startY - rect.top;
  // Copied before it is marked as dragged, so the copy is not faded the way the original is.
  g.ghost = ghost(g.el, rect);
  document.documentElement.dataset.dragging = "";
  window.getSelection()?.removeAllRanges();
  // Kept by the element even off the window, so a release out there still ends the drag.
  try {
    g.el.setPointerCapture(g.pointerId);
  } catch {
    // A pointer the browser no longer tracks has nothing to capture.
  }
  const source = sources.get(g.el);
  flushSync(() => source?.onStart());
  placeGhost(g);
  schedule(g);
}

function schedule(g: Gesture) {
  g.frame ??= window.requestAnimationFrame(() => {
    g.frame = undefined;
    if (gesture !== g) return;
    hover(g);
    // While the pointer rests at an edge the box keeps scrolling, and what is under it changes.
    if (autoScroll(g)) {
      hover(g);
      schedule(g);
    }
  });
}

/** Tell the element under the pointer that something is over it, and whether it would take it. */
function hover(g: Gesture) {
  const under = document.elementFromPoint(g.x, g.y);
  if (under !== g.over) {
    if (g.over) dispatch(g, g.over, "dragleave", under);
    g.over = under;
  }
  g.accepts = under != null && !dispatch(g, under, "dragover", null);
}

/** Dispatches a drag event, and renders what its handlers set. False when it was cancelled. */
function dispatch(g: Gesture, target: Element, type: "dragover" | "dragleave" | "drop", relatedTarget: Element | null): boolean {
  const event = new DragEvent(type, {
    bubbles: true,
    cancelable: true,
    composed: true,
    clientX: g.x,
    clientY: g.y,
    relatedTarget,
    dataTransfer: new DataTransfer(),
  });
  let result = true;
  flushSync(() => {
    result = target.dispatchEvent(event);
  });
  return result;
}

/** Scrolls the nearest box the pointer is at the edge of, on each axis. True when one moved. */
function autoScroll(g: Gesture): boolean {
  const boxes = scrollBoxes(g);
  const x = scrollAlong(g, boxes, "x");
  const y = scrollAlong(g, boxes, "y");
  return x || y;
}

/**
 * The boxes that may scroll, innermost first: those around what is under the pointer, then those
 * around what is dragged, which the pointer may have left by a margin, then the page.
 */
function scrollBoxes(g: Gesture): Element[] {
  const root = document.scrollingElement ?? document.documentElement;
  const boxes: Element[] = [];
  for (const start of [g.over, g.el]) {
    for (let box = start; box && box !== root; box = box.parentElement) {
      const style = getComputedStyle(box);
      const scrolls = (overflow: string) => overflow === "auto" || overflow === "scroll";
      if ((scrolls(style.overflowX) || scrolls(style.overflowY)) && !boxes.includes(box)) boxes.push(box);
    }
  }
  boxes.push(root);
  return boxes;
}

function scrollAlong(g: Gesture, boxes: Element[], axis: "x" | "y"): boolean {
  const root = document.scrollingElement ?? document.documentElement;
  for (const box of boxes) {
    const isRoot = box === root;
    // A box clipped on this axis can still be scrolled from code, which a drag must not do.
    const overflow = axis === "x" ? getComputedStyle(box).overflowX : getComputedStyle(box).overflowY;
    if (!isRoot && overflow !== "auto" && overflow !== "scroll") continue;
    const rect = isRoot ? new DOMRect(0, 0, window.innerWidth, window.innerHeight) : box.getBoundingClientRect();
    if (!reaches(g.x, g.y, rect, axis)) continue;
    const step = axis === "x" ? edgeScroll(g.x, rect.left, rect.right) : edgeScroll(g.y, rect.top, rect.bottom);
    if (step === 0) continue;
    const before = axis === "x" ? box.scrollLeft : box.scrollTop;
    if (axis === "x") box.scrollLeft += step;
    else box.scrollTop += step;
    if ((axis === "x" ? box.scrollLeft : box.scrollTop) !== before) return true;
  }
  return false;
}

/** A copy of the element to follow the pointer, as the browser's drag image did. */
function ghost(el: HTMLElement, rect: DOMRect): HTMLElement {
  const copy = el.cloneNode(true) as HTMLElement;
  // Not a second card to anything that looks for one, nor a second holder of an id.
  for (const node of [copy, ...copy.querySelectorAll("*")]) {
    for (const name of node.getAttributeNames()) {
      if (name === "id" || name.startsWith("data-")) node.removeAttribute(name);
    }
  }
  copy.setAttribute("aria-hidden", "true");
  Object.assign(copy.style, {
    position: "fixed",
    left: "0",
    top: "0",
    width: `${rect.width}px`,
    height: `${rect.height}px`,
    margin: "0",
    pointerEvents: "none",
    zIndex: "2000",
    opacity: "0.85",
    boxShadow: "0 8px 24px rgba(0, 0, 0, 0.25)",
  });
  document.body.appendChild(copy);
  return copy;
}

function placeGhost(g: Gesture) {
  if (g.ghost) g.ghost.style.transform = `translate(${g.x - g.offsetX}px, ${g.y - g.offsetY}px)`;
}

/** The release would click whatever it lands on, such as the card, which would open it. */
function swallowClick() {
  const swallow = (e: MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    window.removeEventListener("click", swallow, true);
  };
  window.addEventListener("click", swallow, true);
  window.setTimeout(() => window.removeEventListener("click", swallow, true), 400);
}

/**
 * After Escape the gesture is gone but the pointer is still down: its release, whenever it comes,
 * clicks nothing. A cancelled pointer clicks nothing anyway.
 */
function swallowRelease(pointerId: number) {
  const done = () => {
    window.removeEventListener("pointerup", onUp, true);
    window.removeEventListener("pointercancel", onCancel, true);
  };
  const onUp = (e: PointerEvent) => {
    if (e.pointerId !== pointerId) return;
    done();
    swallowClick();
  };
  const onCancel = (e: PointerEvent) => {
    if (e.pointerId === pointerId) done();
  };
  window.addEventListener("pointerup", onUp, true);
  window.addEventListener("pointercancel", onCancel, true);
}

/** Put the element back without a drop, as Escape or a cancelled pointer did before. */
function cancel(g: Gesture) {
  if (!g.lifted) {
    stop();
    return;
  }
  if (g.over) dispatch(g, g.over, "dragleave", null);
  finish(g);
}

function finish(g: Gesture) {
  const source = sources.get(g.el);
  try {
    flushSync(() => source?.onEnd());
  } finally {
    stop();
  }
}

/** Forget the gesture and everything it put in place. */
function stop() {
  const g = gesture;
  if (!g) return;
  gesture = null;
  window.clearTimeout(g.timer);
  if (g.frame !== undefined) window.cancelAnimationFrame(g.frame);
  g.ghost?.remove();
  delete document.documentElement.dataset.dragging;
  window.removeEventListener("pointermove", onPointerMove);
  window.removeEventListener("pointerup", onPointerUp);
  window.removeEventListener("pointercancel", onPointerCancel);
  window.removeEventListener("keydown", onKeyDown, true);
  window.removeEventListener("contextmenu", onContextMenu, true);
}
