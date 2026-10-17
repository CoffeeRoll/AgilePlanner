import { i18n } from "./i18n";

/**
 * Client-side image handling. The stack has no file storage, so uploads are stored as
 * resized JPEG data URLs (same pattern as profile avatars) - resizing here keeps them a
 * sane size for the database and the wire.
 */

/** Downscales an image file to fit within maxDim (aspect preserved) as a JPEG data URL. */
export function resizeImageToDataUrl(file: File, maxDim = 1280): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => {
      const img = new Image();
      img.onload = () => {
        const scale = Math.min(1, maxDim / Math.max(img.width, img.height));
        const canvas = document.createElement("canvas");
        canvas.width = Math.round(img.width * scale);
        canvas.height = Math.round(img.height * scale);
        const ctx = canvas.getContext("2d");
        if (!ctx) return reject(new Error(i18n.t("common.image.noCanvas")));
        ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
        resolve(canvas.toDataURL("image/jpeg", 0.85));
      };
      img.onerror = () => reject(new Error(i18n.t("common.image.unreadable")));
      img.src = reader.result as string;
    };
    reader.onerror = () => reject(new Error(i18n.t("common.image.unreadableFile")));
    reader.readAsDataURL(file);
  });
}
