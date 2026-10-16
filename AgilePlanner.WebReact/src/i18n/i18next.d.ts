import "i18next";
import type enUS from "./locales/en-US.json";

/**
 * Types every `t` key against the en-US catalog, so a key that does not exist is a build error
 * rather than the key itself printed on screen. catalog.test.ts checks the other direction.
 */
declare module "i18next" {
  interface CustomTypeOptions {
    defaultNS: "translation";
    resources: { translation: typeof enUS };
  }
}
