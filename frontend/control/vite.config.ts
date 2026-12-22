import react from "@vitejs/plugin-react";
import type { ProxyOptions } from "vite";
import { defineConfig } from "vitest/config";

/** The API routes of the realm control; the SPA screens live under the same `/control` prefix, so only these exact paths and everything under `/control/api/` (data routes: never a screen path) go to the API (dev and preview see ONE origin: no CORS, cookies and the CSRF guard keep working). */
const apiTarget = process.env["API_URL"] ?? "http://127.0.0.1:8080";
const apiPaths = "^/control/(login|renovar|sair|trocar-senha|eu|api/.*)$";
const proxy: Record<string, ProxyOptions> = { [apiPaths]: { target: apiTarget, changeOrigin: false } };

export default defineConfig({
  base: "/control/",
  plugins: [react()],
  build: { cssCodeSplit: false },
  server: { port: 5174, proxy },
  preview: { proxy },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./src/test-setup.ts"],
    css: false,
    include: ["src/**/*.test.{ts,tsx}"],
  },
});
