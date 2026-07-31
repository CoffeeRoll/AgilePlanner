/**
 * Generates the PWA icon set into public/ from the app's brand color and kanban glyph.
 *
 * Committed so the icons are reproducible rather than opaque binaries: re-run with
 * `node scripts/generate-pwa-icons.mjs` after changing BRAND or the glyph. Uses only Node
 * built-ins (zlib) — no image dependency is added to the build.
 */
import { deflateSync } from "node:zlib";
import { writeFileSync, mkdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const OUT = join(dirname(fileURLToPath(import.meta.url)), "..", "public");

/** theme.ts palette.primary.main (light) — keep in sync with the app. */
const BRAND = [0x1b, 0x6e, 0xc2];
const GLYPH = [0xff, 0xff, 0xff];

// ---- PNG encoding -------------------------------------------------------------

const CRC_TABLE = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});

const crc32 = (buf) => {
  let c = 0xffffffff;
  for (const byte of buf) c = CRC_TABLE[(c ^ byte) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
};

const chunk = (type, data) => {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([len, body, crc]);
};

/** RGBA pixel buffer -> PNG (8-bit truecolor+alpha, filter 0). */
function encodePng(rgba, size) {
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0);
  ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = 6; // colour type: RGBA
  // Each scanline is prefixed with its filter byte (0 = None).
  const raw = Buffer.alloc(size * (size * 4 + 1));
  for (let y = 0; y < size; y++) {
    const src = y * size * 4;
    const dst = y * (size * 4 + 1);
    raw[dst] = 0;
    rgba.copy(raw, dst + 1, src, src + size * 4);
  }
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk("IHDR", ihdr),
    chunk("IDAT", deflateSync(raw, { level: 9 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
}

// ---- drawing ------------------------------------------------------------------

/** Inside test for an axis-aligned rounded rectangle. */
const inRoundedRect = (x, y, x0, y0, x1, y1, r) => {
  if (x < x0 || x > x1 || y < y0 || y > y1) return false;
  const cx = Math.min(Math.max(x, x0 + r), x1 - r);
  const cy = Math.min(Math.max(y, y0 + r), y1 - r);
  return (x - cx) ** 2 + (y - cy) ** 2 <= r * r;
};

/** 4x4 supersampled coverage, so edges come out smooth without a rasterizer. */
function coverage(px, py, shape) {
  let hits = 0;
  for (let sy = 0; sy < 4; sy++) {
    for (let sx = 0; sx < 4; sx++) {
      if (shape(px + (sx + 0.5) / 4, py + (sy + 0.5) / 4)) hits++;
    }
  }
  return hits / 16;
}

const blend = (buf, i, [r, g, b], a) => {
  if (a <= 0) return;
  const inv = 1 - a;
  buf[i] = Math.round(buf[i] * inv + r * a);
  buf[i + 1] = Math.round(buf[i + 1] * inv + g * a);
  buf[i + 2] = Math.round(buf[i + 2] * inv + b * a);
  buf[i + 3] = Math.round(buf[i + 3] * inv + 255 * a);
};

/**
 * Draws the icon: a brand-colored tile with three kanban columns of differing height.
 *
 * `fullBleed` squares off the background for maskable icons (the platform applies its own
 * mask, and a pre-rounded tile would get clipped twice). `glyphScale` shrinks the columns
 * so they stay inside the maskable safe zone — the centered circle of 80% diameter.
 */
function drawIcon(size, { fullBleed, glyphScale }) {
  const buf = Buffer.alloc(size * size * 4);
  const s = size / 512; // author at 512, scale down
  const bgRadius = fullBleed ? 0 : 96 * s;

  // Columns: common top, staggered bottoms (the MUI ViewKanban silhouette).
  const bars = [
    [112, 140, 188, 372],
    [218, 140, 294, 300],
    [324, 140, 400, 340],
  ].map(([x0, y0, x1, y1]) => {
    const c = 256;
    const f = (v) => (c + (v - c) * glyphScale) * s;
    return [f(x0), f(y0), f(x1), f(y1)];
  });
  const barRadius = 16 * s * glyphScale;

  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const i = (y * size + x) * 4;
      blend(buf, i, BRAND, coverage(x, y, (px, py) =>
        inRoundedRect(px, py, 0, 0, size, size, bgRadius)));
      for (const [x0, y0, x1, y1] of bars) {
        blend(buf, i, GLYPH, coverage(x, y, (px, py) =>
          inRoundedRect(px, py, x0, y0, x1, y1, barRadius)));
      }
    }
  }
  return buf;
}

// ---- outputs ------------------------------------------------------------------

const ICONS = [
  ["favicon-32x32.png", 32, { fullBleed: false, glyphScale: 1.15 }],
  ["pwa-192x192.png", 192, { fullBleed: false, glyphScale: 1 }],
  ["pwa-512x512.png", 512, { fullBleed: false, glyphScale: 1 }],
  // Maskable: square bleed + inset glyph so no platform mask crops the columns.
  ["pwa-maskable-512x512.png", 512, { fullBleed: true, glyphScale: 0.72 }],
  // iOS home screen: no transparency, no rounding (the OS rounds it).
  ["apple-touch-icon-180x180.png", 180, { fullBleed: true, glyphScale: 0.8 }],
];

mkdirSync(OUT, { recursive: true });
for (const [name, size, opts] of ICONS) {
  writeFileSync(join(OUT, name), encodePng(drawIcon(size, opts), size));
  console.log(`wrote public/${name} (${size}x${size})`);
}
