import { defineConfig } from '@playwright/test'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

export default defineConfig({
    testDir: './tests',
    outputDir: join(tmpdir(), 'factorymind-preview-tests'),
    workers: 1,
    use: { baseURL: 'https://localhost:' + Number(process.env.FM_PREVIEW_PORT || 17443), channel: 'chrome', trace: 'off' },
    reporter: 'line',
})
