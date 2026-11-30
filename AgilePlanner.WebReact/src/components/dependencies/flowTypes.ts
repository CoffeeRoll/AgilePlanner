/**
 * The node and edge shapes the dependency graph hands React Flow.
 */
import type { Edge, Node } from "@xyflow/react";
import type { CardLinkDto, DependencyCardDto } from "../../types";
import type { LinkLook } from "../../dependencies/plan";
import type { RelationOption } from "../../dependencies/describe";

export type CardNodeData = {
  card: DependencyCardDto;
  /** When the card is planned, in words. */
  slot: string;
  problems: number;
  /** Dropped from the side list and not linked yet. */
  staged: boolean;
  /** Not part of a problem while "Only problems" is on. */
  dimmed: boolean;
  /** Whether the user may start a link from this card. */
  canLink: boolean;
  onMenu: (cardId: number, anchor: HTMLElement) => void;
  onOpenGraph: (cardId: number) => void;
};

export type CardFlowNode = Node<CardNodeData, "card">;

export type LaneNodeData = {
  label: string;
  width: number;
  height: number;
  current: boolean;
};

export type LaneFlowNode = Node<LaneNodeData, "lane">;

export type FlowNode = CardFlowNode | LaneFlowNode;

export type LinkEdgeData = {
  link: CardLinkDto;
  look: LinkLook;
  /** "CHK-9 blocks CHK-12". */
  text: string;
  /** For a problem, what is wrong. */
  reason?: string;
  dimmed: boolean;
  canChange: boolean;
  options: RelationOption[];
  onChange: (linkId: number, optionKey: string) => void;
  onRemove: (linkId: number) => void;
};

export type LinkFlowEdge = Edge<LinkEdgeData, "link">;
