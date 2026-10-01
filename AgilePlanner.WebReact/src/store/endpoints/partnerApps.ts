/**
 * The partner-apps menu (AP-25).
 *
 * Two audiences on one resource. Every signed-in user reads the menu, and gets only entries that
 * are switched on and currently resolve; the administration read returns everything, including the
 * entries that cannot be shown and why, plus the deployment providers available to point at.
 */
import { api } from "../apiBase";
import type { PartnerAppDto, PartnerAppsAdminDto, SavePartnerAppDto } from "../../types";

export const partnerAppsApi = api.injectEndpoints({
  endpoints: (build) => ({
    /** The menu as a reader sees it. Drawn on every page. */
    getPartnerApps: build.query<PartnerAppDto[], void>({
      query: () => "partner-apps",
      providesTags: ["PartnerApps"],
    }),

    /** Everything, with reasons, for the System settings tab. */
    getPartnerAppsAdmin: build.query<PartnerAppsAdminDto, void>({
      query: () => "partner-apps/admin",
      providesTags: ["PartnerApps"],
    }),

    /**
     * Replaces the whole menu, in the order given.
     *
     * The whole list because it is one settings value and its order is the array's. There is
     * nothing to address a single entry by.
     */
    savePartnerApps: build.mutation<void, SavePartnerAppDto[]>({
      query: (apps) => ({ url: "partner-apps", method: "PUT", body: { apps } }),
      invalidatesTags: ["PartnerApps"],
    }),
  }),
});

export const {
  useGetPartnerAppsQuery,
  useGetPartnerAppsAdminQuery,
  useSavePartnerAppsMutation,
} = partnerAppsApi;
