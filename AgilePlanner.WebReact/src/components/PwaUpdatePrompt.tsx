import { useEffect, useState } from "react";
import { Alert, Button, Snackbar } from "@mui/material";
import { registerSW } from "virtual:pwa-register";

/**
 * Service-worker registration plus the "new version" toast.
 *
 * The SW is registered with `registerType: "prompt"` (see vite.config.ts), so a new build
 * waits rather than taking over mid-session — reloading underneath someone editing a card
 * would throw away their unsaved text. This offers the reload instead.
 */
export default function PwaUpdatePrompt() {
  const [needRefresh, setNeedRefresh] = useState(false);
  const [offlineReady, setOfflineReady] = useState(false);
  const [update, setUpdate] = useState<(() => Promise<void>) | null>(null);

  useEffect(() => {
    // registerSW is a no-op in dev (devOptions disabled) and when the browser has no
    // serviceWorker support — no guard needed here.
    const updateSW = registerSW({
      onNeedRefresh: () => setNeedRefresh(true),
      onOfflineReady: () => setOfflineReady(true),
    });
    // Stored in a closure: setState would otherwise call the function as an updater.
    setUpdate(() => () => updateSW(true));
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
          AgilePlanner is ready to work offline.
        </Alert>
      </Snackbar>

      <Snackbar open={needRefresh} anchorOrigin={{ vertical: "bottom", horizontal: "left" }}>
        <Alert
          severity="info"
          variant="filled"
          action={
            <Button color="inherit" size="small" onClick={() => void update?.()}>
              Reload
            </Button>
          }
          onClose={() => setNeedRefresh(false)}
        >
          A new version is available.
        </Alert>
      </Snackbar>
    </>
  );
}
