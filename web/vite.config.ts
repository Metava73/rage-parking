import { defineConfig, type Plugin } from "vite";
import { svelte } from "@sveltejs/vite-plugin-svelte";
import path from "path";

const classicScript = (): Plugin => ({
        name: "classic-script",
        enforce: "post",
        transformIndexHtml: (html) => html.replace(/<script type="module" crossorigin/g, "<script defer").replace(/<link rel="stylesheet" crossorigin/g, '<link rel="stylesheet"'),
});

export default defineConfig({
        plugins: [svelte(), classicScript()],
        base: "./",
        publicDir: false,
        logLevel: "warn",
        build: {
                outDir: "../build/web",
                emptyOutDir: true,
                sourcemap: true,
                modulePreload: false,
                rolldownOptions: {
                        checks: { bundlerTimings: false },
                        output: {
                                format: "iife",
                                sourcemapExcludeSources: true,
                                entryFileNames: "assets/[name].js",
                                assetFileNames: "assets/[name].[ext]",
                        },
                },
                target: "safari16.4",
                chunkSizeWarningLimit: 2000,
        },
        resolve: {
                alias: {
                        "@": path.resolve(import.meta.dirname, "../../client/Web"),
                },
                dedupe: ["svelte"],
        },
});
