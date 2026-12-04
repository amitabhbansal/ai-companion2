import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'
import tailwindcss from '@tailwindcss/vite'

// Override only when testing against a separate API instance.
const apiTarget = process.env.API_PROXY_TARGET ?? 'http://localhost:5290'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5174,
    strictPort: true,
    proxy: {
      '/api': apiTarget,
      '/login': apiTarget,
      '/register': apiTarget,
      '/refresh': apiTarget,
    },
  },
})
