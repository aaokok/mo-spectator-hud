import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';
import path from 'node:path';

const host = { target: 'http://127.0.0.1:8770', changeOrigin: true };

export default defineConfig({
  base: '/control/',
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      '@mo-hud/shared': path.resolve(__dirname, '../../packages/shared/src/index.ts')
    }
  },
  server: {
    proxy: {
      '/api': host,
      '/icons': host,
      '/flags': host,
      '/custom_icons': host,
      '/data': host,
      '/overlay': host
    }
  }
});
