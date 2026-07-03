import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// Aspire injects PORT; fall back to 5173 for standalone `npm run dev`.
const port = process.env.PORT ? Number(process.env.PORT) : 5173;

export default defineConfig({
  plugins: [react()],
  server: {
    port,
    strictPort: false,
  },
});
