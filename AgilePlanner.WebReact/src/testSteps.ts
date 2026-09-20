/** Working-copy shapes and (de)serialization for test-plan steps and the reusable-set library. */

/**
 * The editor's working copy of one plan entry. An entry is either an INLINE step (its own
 * content, `templateId` null) or a REFERENCE to a reusable set (`templateId` set, content
 * empty) whose steps are pulled live from the library and shown read-only.
 */
export interface DraftStep {
  id?: number;
  /** When set, this entry references a reusable set instead of holding its own content. */
  templateId?: number | null;
  description: string;
  expectedResult: string;
  notes: string;
  imageDataUrl: string | null;
}

export const blankStep = (): DraftStep => ({ description: "", expectedResult: "", notes: "", imageDataUrl: null });

/** A reference entry pointing at a reusable set. */
export const refEntry = (templateId: number): DraftStep => ({
  templateId,
  description: "",
  expectedResult: "",
  notes: "",
  imageDataUrl: null,
});

export const isRef = (s: DraftStep): boolean => s.templateId != null;

/** Stable comparison key for the dirty check (ignores nothing - id/ref changes count). */
export const stepsKey = (steps: DraftStep[]) =>
  JSON.stringify(steps.map((s) => [s.id ?? 0, s.templateId ?? 0, s.description, s.expectedResult, s.notes, s.imageDataUrl]));

/** Serialize steps for a library set (ids/positions dropped - a set is content only). */
export function serializeSteps(steps: DraftStep[]): string {
  return JSON.stringify(
    steps.map((s) => ({
      description: s.description,
      expectedResult: s.expectedResult,
      notes: s.notes || null,
      imageDataUrl: s.imageDataUrl,
    })),
  );
}

/** Parse a library set's stepsJson into fresh (id-less) draft steps. Malformed -> empty. */
export function parseSetSteps(json: string): DraftStep[] {
  try {
    const parsed: unknown = JSON.parse(json);
    if (!Array.isArray(parsed)) return [];
    return parsed.map((s) => {
      const o = (s ?? {}) as Record<string, unknown>;
      return {
        description: typeof o.description === "string" ? o.description : "",
        expectedResult: typeof o.expectedResult === "string" ? o.expectedResult : "",
        notes: typeof o.notes === "string" ? o.notes : "",
        imageDataUrl: typeof o.imageDataUrl === "string" ? o.imageDataUrl : null,
      };
    });
  } catch {
    return [];
  }
}
