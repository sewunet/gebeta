import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";
import { createReadStream, readdirSync, readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import type { Plugin } from "vite";

/** What pdf.js fetches only for some PDFs (fonts that are not in the file, old image formats), served by us at /pdfjs/: nothing comes from another site. */
function pdfjsFiles(): Plugin {
  const root = fileURLToPath(new URL("./node_modules/pdfjs-dist/", import.meta.url));
  const files = ["cmaps", "standard_fonts", "wasm", "iccs"].flatMap((dir) => readdirSync(root + dir).map((name) => `${dir}/${name}`)).filter((f) => !/quickjs/i.test(f)); // no scripts of a PDF are ever run
  return {
    name: "pdfjs-files",
    configureServer(server) {
      server.middlewares.use("/pdfjs", (request, response, next) => {
        const file = (request.url ?? "").split("?")[0].slice(1);
        if (!files.includes(file)) return next();
        response.setHeader("Content-Type", file.endsWith(".wasm") ? "application/wasm" : file.endsWith(".js") ? "text/javascript" : "application/octet-stream");
        createReadStream(root + file).pipe(response);
      });
    },
    generateBundle() {
      for (const file of files) this.emitFile({ type: "asset", fileName: `pdfjs/${file}`, source: readFileSync(root + file) });
    },
  };
}

// In development the React app runs on :5173 and /api is proxied to the Gebeta API,
// so the browser sees one origin (no CORS). GEBETA_API defaults to the Docker server container.
export default defineConfig({
  plugins: [react(), pdfjsFiles()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      "/api": { target: globalThis.process?.env.GEBETA_API ?? "http://localhost:5090", changeOrigin: true },
    },
  },
  test: {
    environment: "node",
  },
});
