import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  // The browser calls /api on the app origin so session cookies stay same-site.
  const target = env.API_PROXY_TARGET || 'http://127.0.0.1:8100';
  return {
    plugins: [react(), tailwindcss()],
    server: { port: 5273, strictPort: true, proxy: { '/api': target } },
  };
});
