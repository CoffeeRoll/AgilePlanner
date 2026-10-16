import React from "react";
import ReactDOM from "react-dom/client";
import { Provider } from "react-redux";
import { store } from "./store/store";
// Initializes on import, so i18next and the page's `lang` are set before the first render, signed
// in or not. LocaleGate then settles the user's own locale.
import "./i18n";
import AuthGate from "./components/AuthGate";
import LocaleGate from "./components/LocaleGate";
import ThemeModeProvider from "./components/ThemeModeProvider";
import PwaUpdatePrompt from "./components/PwaUpdatePrompt";
import App from "./App";
import { loadPlugins } from "./plugin-loader";

// Plugins are loaded BEFORE the first render, which is what lets every slot stay synchronous:
// nav items, routes and editor actions are plain arrays that consumers read while rendering,
// with no loading state to thread through components that have nothing to do with plugins.
//
// The cost is that the app waits on them, so the loader never rejects and never hangs on a
// single plugin - a failure there is one missing feature, not a blank page.
void loadPlugins().then(() => {
  ReactDOM.createRoot(document.getElementById("root")!).render(
    <React.StrictMode>
      <Provider store={store}>
        <ThemeModeProvider>
          <AuthGate>
            <LocaleGate>
              <App />
            </LocaleGate>
          </AuthGate>
          {/* Outside AuthGate on purpose: the service worker (and installability) belong to
              the app shell, not to a signed-in session - inside, it would never register
              for a signed-out visitor, which is exactly when the install prompt appears. */}
          <PwaUpdatePrompt />
        </ThemeModeProvider>
      </Provider>
    </React.StrictMode>,
  );
});
