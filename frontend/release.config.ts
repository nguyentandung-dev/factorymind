import { defineConfig } from '@playwright/test'
import config from './playwright.config'

export default defineConfig({
    ...config, testDir: '.', testMatch: 'release.spec.ts', timeout: 120000,
})
