import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';
import path from 'node:path';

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
      '/api': 'http://127.0.0.1:8770',
      '/icons': 'http://127.0.0.1:8770',
      '/flags': 'http://127.0.0.1:8770',
      '/custom_icons': 'http://127.0.0.1:8770',
      '/data': 'http://127.0.0.1:8770',
      '/overlay': 'http://127.0.0.1:8770'
    }
  }
});
