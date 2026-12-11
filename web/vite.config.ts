import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'

// The browser only ever talks to the staff API (same origin via this proxy, so no CORS).
// It never calls the partner listener: the API does that server-side.
const api = { target: process.env.API_URL ?? 'http://localhost:5181', changeOrigin: false }

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  server: { port: 5173, proxy: { '/api': api, '/health': api } },
  preview: { port: 5173, proxy: { '/api': api, '/health': api } },
})
