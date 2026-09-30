/**
 * System banners (AP-24).
 *
 * Two audiences on one resource. Every signed-in user reads `visible`, which is the ACTIVE
 * banners; administrators read the full list, which includes the inactive ones.
 *
 * Dismissals are not here. They live in the reader's own browser (see ../banners), because a
 * dismissal is a reading convenience rather than a fact about the deployment.
 */
import { api } from "../apiBase";
import type { BannerDto, SaveBannerDto } from "../../types";

export const bannersApi = api.injectEndpoints({
  endpoints: (build) => ({
    /**
     * What the caller should see right now: the instance-wide banners, plus those of the project
     * they are looking at. Read on every page load.
     *
     * `projectId` is the project IN VIEW, not one they belong to. The server checks access to it
     * and ignores an id the caller cannot reach, so a bad one costs the instance-wide banners
     * nothing.
     */
    getVisibleBanners: build.query<BannerDto[], number | null>({
      query: (projectId) => (projectId ? `banners/visible?projectId=${projectId}` : "banners/visible"),
      providesTags: ["Banners"],
    }),

    /** Every banner, active or not, for the System settings tab. */
    getBanners: build.query<BannerDto[], void>({
      query: () => "banners",
      providesTags: ["Banners"],
    }),

    createBanner: build.mutation<BannerDto, SaveBannerDto>({
      query: (body) => ({ url: "banners", method: "POST", body }),
      invalidatesTags: ["Banners"],
    }),

    updateBanner: build.mutation<BannerDto, { id: number; body: SaveBannerDto }>({
      query: ({ id, body }) => ({ url: `banners/${id}`, method: "PUT", body }),
      invalidatesTags: ["Banners"],
    }),

    deleteBanner: build.mutation<void, number>({
      query: (id) => ({ url: `banners/${id}`, method: "DELETE" }),
      invalidatesTags: ["Banners"],
    }),

    /** The ids in the order they should appear, first to last. */
    reorderBanners: build.mutation<void, number[]>({
      query: (ids) => ({ url: "banners/order", method: "PUT", body: { ids } }),
      invalidatesTags: ["Banners"],
    }),

    // ---- One project's banners, managed from its settings page ----
    // A parallel set rather than a scope argument on the ones above, because they are different
    // routes with different authorization: these are open to that project's admins.

    getProjectBanners: build.query<BannerDto[], number>({
      query: (projectId) => `projects/${projectId}/banners`,
      providesTags: ["Banners"],
    }),

    createProjectBanner: build.mutation<BannerDto, { projectId: number; body: SaveBannerDto }>({
      query: ({ projectId, body }) => ({ url: `projects/${projectId}/banners`, method: "POST", body }),
      invalidatesTags: ["Banners"],
    }),

    updateProjectBanner: build.mutation<
      BannerDto,
      { projectId: number; id: number; body: SaveBannerDto }
    >({
      query: ({ projectId, id, body }) => ({
        url: `projects/${projectId}/banners/${id}`,
        method: "PUT",
        body,
      }),
      invalidatesTags: ["Banners"],
    }),

    deleteProjectBanner: build.mutation<void, { projectId: number; id: number }>({
      query: ({ projectId, id }) => ({ url: `projects/${projectId}/banners/${id}`, method: "DELETE" }),
      invalidatesTags: ["Banners"],
    }),

    reorderProjectBanners: build.mutation<void, { projectId: number; ids: number[] }>({
      query: ({ projectId, ids }) => ({
        url: `projects/${projectId}/banners/order`,
        method: "PUT",
        body: { ids },
      }),
      invalidatesTags: ["Banners"],
    }),
  }),
});

export const {
  useGetVisibleBannersQuery,
  useGetBannersQuery,
  useCreateBannerMutation,
  useUpdateBannerMutation,
  useDeleteBannerMutation,
  useReorderBannersMutation,
  useGetProjectBannersQuery,
  useCreateProjectBannerMutation,
  useUpdateProjectBannerMutation,
  useDeleteProjectBannerMutation,
  useReorderProjectBannersMutation,
} = bannersApi;
