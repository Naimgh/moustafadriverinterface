import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Locally the API runs on https://localhost:7090 (dotnet run in src/DeliveryTracker.Api).
// On AWS, CloudFront serves this app and the API from one address, so the same relative /api/v1 paths work.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: 'https://localhost:7090', changeOrigin: true, secure: false },
    },
  },
  build: { outDir: 'dist', sourcemap: false },
  test: { environment: 'jsdom' },
});
