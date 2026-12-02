import { defineConfig } from 'vitest/config';
import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';

// The hub serves the built dashboard from its wwwroot.
const hubWwwroot = '../hub/src/Hub.Server/wwwroot';
// The hub's address while developing; the dev server forwards API calls to it. A hub on this PC by
// default; HUB_URL points it at another one (your running hub), so the bulbs aren't polled by two.
const hub = process.env.HUB_URL ?? 'http://localhost:8090';

export default defineConfig({
  plugins: [
    sveltekit({
      compilerOptions: {
        // Runes mode everywhere except libraries. Can be removed in Svelte 6.
        runes: ({ filename }) =>
          filename.split(/[/\\]/).includes('node_modules') ? undefined : true
      },
      // Single-page app: every route falls back to 200.html, which the hub serves for unknown paths.
      adapter: adapter({ pages: hubWwwroot, assets: hubWwwroot, fallback: '200.html' })
    })
  ],
  server: {
    proxy: {
      '/api': { target: hub, changeOrigin: true },
      '/healthz': { target: hub, changeOrigin: true }
    }
  },
  test: {
    expect: { requireAssertions: true },
    projects: [
      {
        extends: './vite.config.ts',
        test: {
          name: 'unit',
          environment: 'node',
          include: ['src/**/*.{test,spec}.{js,ts}'],
          exclude: ['src/**/*.svelte.{test,spec}.{js,ts}']
        }
      }
    ]
  }
});
