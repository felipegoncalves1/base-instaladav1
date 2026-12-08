/// <reference types="vitest" />
import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import { appVersionPlugin, createAppVersion } from './build/appVersion'

const appVersion = createAppVersion(process.cwd())

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), appVersionPlugin(appVersion)],
  define: {
    // Identifica o build em execução; comparado com /version.json (aviso de nova versão).
    __APP_VERSION__: JSON.stringify(appVersion.version),
    __APP_BUILD__: JSON.stringify(appVersion.build),
  },
  test: {
    globals: true,
    environment: 'jsdom',
    setupFiles: './src/setupTests.ts',
    pool: 'vmThreads',
    testTimeout: 20000,
    // index.css lido como texto (?raw) pelo teste de contraste dos tokens de cor.
    css: { include: [/src[\\/]index\.css/] },
  },
})
