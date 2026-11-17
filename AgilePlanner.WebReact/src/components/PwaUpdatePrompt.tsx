import { useEffect, useRef, useState } from "react";
import { Alert, Button, Snackbar } from "@mui/material";
import { useTranslation } from "react-i18next";import { registerSW } from "virtual:pwa-register";

/**
 * Service-worker registration plus the "new version" toast.
 *
 * The SW is registered with `registerType: "prompt"` (see vite.config.ts), so a new build
 * waits rather than taking over mid-session - reloading underneath someone editing a card
 * would throw away their unsaved text. This offers the reload instead.
 */
export default function PwaUpdatePrompt() {
  const { t } = useTranslation();  const [needRefresh, setNeedRefresh] = useState(false);
  const [offlineReady, setOfflineReady] = useState(false);
  // Not state: nothing renders from it, the button only calls it.
  const update = useRef<(() => Promise<void>) | null>(null);

  useEffect(() => {
    // registerSW is a no-op in dev (devOptions disabled) and when the browser has no
    // serviceWorker support - no guard needed here.
    const updateSW = registerSW({
      onNeedRefresh: () => setNeedRefresh(true),
      onOfflineReady: () => setOfflineReady(true),
    });
    update.current = () => updateSW(true);
  }, []);

  return (
    <>
      <Snackbar
        open={offlineReady && !needRefresh}
        autoHideDuration={4000}
        onClose={() => setOfflineReady(false)}
        anchorOrigin={{ vertical: "bottom", horizontal: "left" }}
      >
        <Alert severity="success" variant="filled" onClose={() => setOfflineReady(false)}>
          {t("shell.update.offlineReady")}
        </Alert>
      </Snackbar>

      <Snackbar open={needRefresh} anchorOrigin={{ vertical: "bottom", horizontal: "left" }}>
        <Alert
          severity="info"
          variant="filled"
          action={
            <Button color="inherit" size="small" onClick={() => void update.current?.()}>
              {t("shell.update.reload")}
            </Button>
          }
          onClose={() => setNeedRefresh(false)}
        >
          {t("shell.update.available")}
        </Alert>
      </Snackbar>
    </>
  );
}
