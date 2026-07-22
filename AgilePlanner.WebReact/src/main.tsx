import React from "react";
import ReactDOM from "react-dom/client";
import { Provider } from "react-redux";
import { store } from "./store/store";
import AuthGate from "./components/AuthGate";
import ThemeModeProvider from "./components/ThemeModeProvider";
import PwaUpdatePrompt from "./components/PwaUpdatePrompt";
import App from "./App";

ReactDOM.createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <Provider store={store}>
      <ThemeModeProvider>
        <AuthGate>
          <App />
        </AuthGate>
        {/* Outside AuthGate on purpose: the service worker (and installability) belong to
            the app shell, not to a signed-in session — inside, it would never register
            for a signed-out visitor, which is exactly when the install prompt appears. */}
        <PwaUpdatePrompt />
      </ThemeModeProvider>
    </Provider>
  </React.StrictMode>,
);
