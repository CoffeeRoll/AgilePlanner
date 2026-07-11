import React from "react";
import ReactDOM from "react-dom/client";
import { Provider } from "react-redux";
import { store } from "./store/store";
import AuthGate from "./components/AuthGate";
import ThemeModeProvider from "./components/ThemeModeProvider";
import App from "./App";

ReactDOM.createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <Provider store={store}>
      <ThemeModeProvider>
        <AuthGate>
          <App />
        </AuthGate>
      </ThemeModeProvider>
    </Provider>
  </React.StrictMode>,
);
