import { useEffect, useRef, useState } from "react";
import { Box, Chip, IconButton, Link, Tooltip, Typography, useTheme } from "@mui/material";
import CloseIcon from "@mui/icons-material/Close";
import { useTranslation } from "react-i18next";import { Link as RouterLink, useLocation } from "react-router-dom";
import {
  activeProjectId,
  bannerBackground,
  dismissBanner,
  externalLinkProps,
  isInternalHref,
  pruneDismissals,
  segmentColor,
  visibleBanners,
  type BannerDismissals,
} from "../banners";
import { prefKeys } from "../prefs";
import { useIsPhone } from "../hooks/useIsPhone";
import { readJsonPref, writeJsonPref } from "../storage";
import { useGetVisibleBannersQuery } from "../store/api";
import type { BannerDto, BannerSegmentDto } from "../types";

/**
 * The strip of system notices, rendered inside the fixed top bar so it sits directly beneath the
 * navigation bar and spans the full width.
 *
 * Because the bar is `position: fixed`, everything below it is cleared by spacers rather than by
 * document flow. A strip that changes height - banners are added, and dismissed ones vanish -
 * would therefore leave the page either overlapped or gapped. It reports its own height instead
 * of anyone guessing, which is why `onHeightChange` exists.
 */
export default function BannerStrip({
  onHeightChange,
}: {
  onHeightChange?: (height: number) => void;
}) {
  // The project in view, from the URL. AppLayout wraps <Routes> rather than sitting inside one,
  // so useParams sees nothing here and the path is the only thing that knows.
  const projectId = activeProjectId(useLocation().pathname);
  const { data: published } = useGetVisibleBannersQuery(projectId);
  // Dismissals live in this browser, not in the database. A dismissal is a reading convenience
  // of the same kind as a collapsed sidebar, and keying it by the banner's `updatedAt` is what
  // makes an edited banner reappear without anything server-side to clear.
  const [dismissed, setDismissed] = useState<BannerDismissals>(() =>
    readJsonPref<BannerDismissals>(prefKeys.bannerDismissals, {}),
  );
  const banners = published ? visibleBanners(published, dismissed) : undefined;
  const ref = useRef<HTMLDivElement | null>(null);

  const hide = (banner: BannerDto) => {
    // Pruned here rather than on load, so the map is bounded without an effect that writes state
    // during render. Dismissing is the only thing that grows it.
    const next = pruneDismissals(dismissBanner(dismissed, banner), published ?? []);
    setDismissed(next);
    writeJsonPref(prefKeys.bannerDismissals, next);
  };

  useEffect(() => {
    const el = ref.current;
    if (!el || !onHeightChange) {
      return;
    }
    // A ResizeObserver rather than measuring once after render: the height also changes when the
    // window narrows and a long banner wraps onto another line, which no render of ours observes.
    const observer = new ResizeObserver(() => onHeightChange(el.getBoundingClientRect().height));
    observer.observe(el);
    onHeightChange(el.getBoundingClientRect().height);
    return () => {
      observer.disconnect();
      onHeightChange(0);
    };
  }, [onHeightChange, banners]);

  if (!banners || banners.length === 0) {
    return null;
  }

  return (
    <Box ref={ref}>
      {banners.map((banner) => (
        <BannerRow key={banner.id} banner={banner} onHide={() => hide(banner)} />
      ))}
    </Box>
  );
}

function BannerRow({ banner, onHide }: { banner: BannerDto; onHide: () => void }) {
  const theme = useTheme();
  const { t } = useTranslation();
  // On a phone each notice shows one line until it is tapped (Specs/MobileLayout.md D5), so a
  // long one does not push the page down by a third of the screen. Clamped visually only: the
  // whole text stays in the page for a screen reader. A desktop shows every line, as before.
  const isPhone = useIsPhone();
  const [expanded, setExpanded] = useState(false);
  const clamped = isPhone && !expanded;
  const background = bannerBackground(banner.backgroundColor, theme.palette.background.paper);
  // An administrator picks the background; nobody picks a foreground for the segments that did
  // not set one. Deriving it means a dark background does not produce dark-on-dark text, which is
  // the failure that makes a colour picker feel broken.
  const foreground = theme.palette.getContrastText(background);

  return (
    <Box
      role="status"
      sx={{
        position: "relative",
        backgroundColor: background,
        color: foreground,
        // Room on BOTH sides for the dismiss control, so centred text is centred in the strip
        // rather than pushed left by a button that only some banners have.
        px: 6,
        py: 0.75,
        borderTop: 1,
        borderColor: "divider",
      }}
    >
      <Typography
        variant="body2"
        // A tap on a link in the notice follows the link rather than toggling.
        onClick={isPhone ? (e) => !(e.target as HTMLElement).closest("a") && setExpanded((x) => !x) : undefined}
        sx={{
          textAlign: "center",
          ...(clamped ? { display: "-webkit-box", WebkitLineClamp: 1, WebkitBoxOrient: "vertical", overflow: "hidden" } : {}),
          ...(isPhone ? { cursor: "pointer" } : {}),
        }}
      >
        {banner.projectKey && (
          // Says plainly that this notice is one project's, not the deployment's. Inline rather
          // than pinned to an edge so it travels with the centred text instead of sitting alone
          // on the far side of the strip.
          <Chip
            component="span"
            size="small"
            label={banner.projectKey}
            sx={{
              mr: 1,
              height: 18,
              color: "inherit",
              borderColor: "currentColor",
              verticalAlign: "text-bottom",
            }}
            variant="outlined"
          />
        )}
        <BannerSegments segments={banner.segments} fallbackColor={foreground} />
      </Typography>

      {banner.isDismissible && (
        <Tooltip title={t("shell.banner.hideHint")}>
          <span>
            <IconButton
              size="small"
              aria-label={t("shell.banner.dismiss")}
              onClick={onHide}
              // Out of flow, so it cannot shift the centred text off centre.
              sx={{ position: "absolute", right: 4, top: "50%", transform: "translateY(-50%)", color: "inherit" }}
            >
              <CloseIcon fontSize="small" />
            </IconButton>
          </span>
        </Tooltip>
      )}
    </Box>
  );
}

/**
 * Renders a banner's segments. Exported so the administration preview draws with the same code
 * the strip does, rather than an approximation of it that can drift.
 */
export function BannerSegments({
  segments,
  fallbackColor,
}: {
  segments: BannerSegmentDto[];
  fallbackColor: string;
}) {
  return (
    <>
      {segments.map((segment, i) => (
        <Segment key={i} segment={segment} fallbackColor={fallbackColor} />
      ))}
    </>
  );
}

function Segment({
  segment,
  fallbackColor,
}: {
  segment: BannerSegmentDto;
  fallbackColor: string;
}) {
  const style = {
    color: segmentColor(segment, fallbackColor),
    fontWeight: segment.bold ? 600 : undefined,
    // Spaces an author typed at either end of a segment are how segments get separated, and HTML
    // would otherwise collapse a leading or trailing one away at the element boundary.
    whiteSpace: "pre-wrap" as const,
  };

  if (!segment.href) {
    return <Box component="span" sx={style}>{segment.text}</Box>;
  }

  // A path stays inside the router, so an internal link does not reload the whole app. Anything
  // else is external and opens in a new tab with the opener severed. Both rules live in
  // ../banners so they are pinned by tests rather than restated here.
  return isInternalHref(segment.href) ? (
    <Link component={RouterLink} to={segment.href} sx={{ ...style, textDecoration: "underline" }}>
      {segment.text}
    </Link>
  ) : (
    <Link href={segment.href} {...externalLinkProps()} sx={{ ...style, textDecoration: "underline" }}>
      {segment.text}
    </Link>
  );
}
