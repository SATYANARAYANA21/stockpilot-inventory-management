import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: {
    strictPort: true,
    proxy: {
      '/api': process.env.STOCKPILOT_API || 'http://localhost:5045',
      '/health': process.env.STOCKPILOT_API || 'http://localhost:5045',
    },
  },
});
