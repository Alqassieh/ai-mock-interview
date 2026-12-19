import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    strictPort: true, // the API's CORS policy allows exactly this origin
    allowedHosts: ['.app.github.dev'], // GitHub Codespaces forwarded URLs
    proxy: {
      '/api': 'http://localhost:5080',
    },
  },
})
