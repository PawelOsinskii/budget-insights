import { defineConfig, devices } from '@playwright/test'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

// Każde uruchomienie na świeżej, pustej bazie w katalogu tymczasowym – nigdy na Twoich danych.
const db = join(tmpdir(), `budget-e2e-${Date.now()}.db`)
const port = 5090

export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  // Bez ponownych prób: testy idą po kolei na jednej bazie, powtórka zaczęłaby od już skonfigurowanego budżetu
  retries: 0,
  reporter: [['html', { open: 'never' }], ['list']],
  use: {
    baseURL: `http://localhost:${port}`,
    locale: 'pl-PL',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    // Lokalnie Edge z systemu (bez pobierania przeglądarek), w CI – Chromium z Playwright.
    channel: process.env.CI ? undefined : 'msedge',
  },
  projects: [
    { name: 'desktop', testMatch: 'budget.spec.ts', use: { ...devices['Desktop Chrome'], channel: process.env.CI ? undefined : 'msedge' } },
    // Telefon: po imporcie z projektu „desktop” sprawdza układ na wąskim ekranie
    { name: 'telefon', testMatch: 'phone.spec.ts', dependencies: ['desktop'], use: { ...devices['Pixel 7'], channel: process.env.CI ? undefined : 'msedge' } },
  ],
  webServer: {
    command: `dotnet run --project ../src/Api -c Release --no-launch-profile -- --urls http://localhost:${port} --DbPath "${db}" --Today 2026-12-14`,
    url: `http://localhost:${port}/api/categories`,
    timeout: 180_000,
    reuseExistingServer: false,
  },
})
