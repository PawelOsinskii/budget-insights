import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Build trafia do API (src/Api/wwwroot) – aplikacja działa wtedy z jednego adresu: http://localhost:5080
export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': 'http://localhost:5080' } },
  build: { outDir: '../src/Api/wwwroot', emptyOutDir: true },
})
