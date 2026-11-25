import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Geliştirmede /api istekleri gateway'e (docker compose: localhost:8080) yönlendirilir.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { '/api': process.env.VITE_GATEWAY_URL ?? 'http://localhost:8080' },
  },
})
