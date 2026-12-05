/**
 * The dependency graph and the planning page's problem counts (Specs/DependencyGraph.md). Links
 * themselves are made and changed through the card link endpoints in `cards.ts`.
 *
 * Both reads ride the Links, Cards, Sprints and LinkTypes tags: a link made in the card editor, a
 * card moved to another sprint, or a type switched to "Sets an order" all change what the graph
 * shows and which problems it finds.
 */
import { api } from "../apiBase";
import type { DependencyGraphDto, DependencyProblemCountDto, DependencyScopeKind } from "../../types";

export interface DependencyGraphArgs {
  projectId: number;
  scope: DependencyScopeKind;
  id?: number | null;
  depth?: number | null;
}

export const dependenciesApi = api.injectEndpoints({
  endpoints: (build) => ({
    getDependencyGraph: build.query<DependencyGraphDto, DependencyGraphArgs>({
      query: ({ projectId, scope, id, depth }) => {
        const params = new URLSearchParams({ scope });
        if (id != null) params.set("id", String(id));
        if (depth != null) params.set("depth", String(depth));
        return `projects/${projectId}/dependencies?${params}`;
      },
      providesTags: ["Links", "Cards", "Sprints", "LinkTypes"],
    }),
    getDependencyProblems: build.query<DependencyProblemCountDto[], number>({
      query: (projectId) => `projects/${projectId}/dependencies/problems`,
      providesTags: ["Links", "Cards", "Sprints", "LinkTypes"],
    }),
  }),
});

export const { useGetDependencyGraphQuery, useGetDependencyProblemsQuery } = dependenciesApi;
