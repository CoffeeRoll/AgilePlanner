/**
 * System banners (AP-24).
 *
 * Two audiences on one resource. Every signed-in user reads `visible`, which the server has
 * already filtered to the active banners minus their own dismissals; administrators read the
 * full list, which includes the inactive ones.
 */
import { api } from "../apiBase";
import type { BannerDto, SaveBannerDto } from "../../types";

export const bannersApi = api.injectEndpoints({
  endpoints: (build) => ({
    /** What the caller should see right now. Read on every page load. */
    getVisibleBanners: build.query<BannerDto[], void>({
      query: () => "banners/visible",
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

    /**
     * Hides one banner for the calling user, permanently.
     *
     * Invalidates the same tag as the admin routes, so the strip reflects it without the
     * component keeping its own list of what it has hidden.
     */
    dismissBanner: build.mutation<void, number>({
      query: (id) => ({ url: `banners/${id}/dismiss`, method: "POST" }),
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
  useDismissBannerMutation,
} = bannersApi;
