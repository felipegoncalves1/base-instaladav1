import js from '@eslint/js'
import globals from 'globals'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import tseslint from 'typescript-eslint'
import { defineConfig, globalIgnores } from 'eslint/config'
import legacyApi from './eslint.legacy-api.json' with { type: 'json' }

// Camada de services: a API (services/api, axios) só é chamada de src/services/**
// e de arquivos *Service.ts. AuthContext é a infraestrutura da sessão. Arquivos
// antigos ainda pendentes ficam em eslint.legacy-api.json (lista que só diminui).
const API_LAYER_ALLOWED = [
  'src/services/**',
  'src/**/*Service.ts',
  'src/context/AuthContext.tsx',
  'src/tests/**',
  'src/**/__tests__/**',
  'src/**/*.test.{ts,tsx}',
  'src/setupTests.ts',
]

export default defineConfig([
  globalIgnores(['dist']),
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommended,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
    ],
    languageOptions: {
      globals: globals.browser,
    },
    rules: {
      '@typescript-eslint/no-explicit-any': 'off',
      '@typescript-eslint/no-unused-vars': 'warn',
      'react-hooks/set-state-in-effect': 'off',
      'react-hooks/exhaustive-deps': 'off',
      'react-refresh/only-export-components': 'off',
    }
  },
  {
    files: ['src/**/*.{ts,tsx}'],
    ignores: [...API_LAYER_ALLOWED, ...legacyApi.files],
    rules: {
      'no-restricted-imports': ['error', {
        patterns: [{
          group: ['**/services/api', 'axios'],
          message: 'Chame a API por um service em src/services (ex.: clientesService.list). Telas e componentes não importam services/api nem axios.',
        }],
        paths: [{
          name: 'sonner',
          message: 'Use notify (components/ui/Toast): regras de tempo, acessibilidade e deduplicação ficam num lugar só.',
        }],
      }],
    },
  },
  {
    // O Toast é o único lugar que fala com o sonner.
    files: ['src/components/ui/Toast.tsx'],
    rules: { 'no-restricted-imports': 'off' },
  },
])
