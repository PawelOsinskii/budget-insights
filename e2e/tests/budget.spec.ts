import { expect, test, type Page } from '@playwright/test'
import { mkdtempSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

// Testy idą po kolei na jednej bazie: import → przegląd → operacje → reguły → usuwanie konta.
test.describe.configure({ mode: 'serial' })

/** Wygenerowane wyciągi pobrane z aplikacji (fikcyjna osoba) i zapisane jako zwykłe pliki do wgrania. */
async function sampleFiles(page: Page) {
  const dir = mkdtempSync(join(tmpdir(), 'wyciagi-'))
  const files: Record<string, string> = {}
  for (const name of ['pko.pdf', 'mbank.csv', 'revolut.csv']) {
    const res = await page.request.get(`/api/samples/${name}`)
    expect(res.ok()).toBeTruthy()
    files[name] = join(dir, name)
    writeFileSync(files[name], await res.body())
  }
  return files
}

async function importFile(page: Page, account: string, file: string) {
  await page.getByRole('button', { name: /Import/ }).click()
  await page.getByLabel('Konto').fill(account)
  await page.locator('input[type=file]').setInputFiles(file)
  await page.getByRole('button', { name: 'Wczytaj', exact: true }).click()
}

test('pusta aplikacja prowadzi do importu', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByRole('heading', { name: /Wgraj wyciągi/ })).toBeVisible()
  await expect(page.getByText('Jeszcze nic nie wczytano')).toBeVisible()
})

test('import PDF i dwóch CSV z różnych banków', async ({ page }) => {
  const f = await sampleFiles(page)
  await page.goto('/')
  await importFile(page, 'PKO', f['pko.pdf'])
  await expect(page.getByText(/pko\.pdf: dodano 16 operacji/)).toBeVisible()
  await importFile(page, 'mBank', f['mbank.csv'])
  await expect(page.getByText(/mbank\.csv: dodano \d+ operacji/)).toBeVisible()
  await importFile(page, 'Revolut', f['revolut.csv'])
  await expect(page.getByText(/revolut\.csv: dodano \d+ operacji.*przelewy własne/)).toBeVisible()

  // Ponowne wgranie tego samego pliku nie dubluje operacji
  await importFile(page, 'PKO', f['pko.pdf'])
  await expect(page.getByText(/pko\.pdf: dodano 0 operacji, pominięto 16 już wczytanych/)).toBeVisible()
  await expect(page.locator('.accounts li')).toHaveCount(3)
})

test('przegląd miesiąca: bilans, podpowiedzi i stałe płatności', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Przegląd/ }).click()
  await expect(page.locator('.month-nav b')).toHaveText(/listopad 2026/i)
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).toContainText('8750')
  await expect(page.locator('.tile', { hasText: 'Bilans miesiąca' })).toContainText('na plusie')

  const tips = page.locator('.insights li')
  await expect(tips.filter({ hasText: 'Restauracje i kawiarnie' })).toContainText('względem średniej')
  await expect(tips.filter({ hasText: 'Zabka Warszawa' })).toContainText('razy w miesiącu')
  await expect(tips.filter({ hasText: 'z których można zrezygnować' })).toContainText('Netflix')
  await expect(page.getByRole('img', { name: 'Wpływy i wydatki w kolejnych miesiącach' })).toBeVisible()

  // Poprzedni miesiąc strzałką
  await page.getByRole('button', { name: 'Poprzedni miesiąc' }).click()
  await expect(page.locator('.month-nav b')).toHaveText(/październik 2026/i)
})

test('symulator: ograniczenie kategorii o 50% pokazuje roczną oszczędność', async ({ page }) => {
  await page.goto('/')
  const sim = page.locator('.card', { hasText: 'A gdyby tak ograniczyć' })
  await sim.getByRole('slider').fill('50')
  await expect(sim).toContainText('50%')
  await expect(sim).toContainText(/Zostaje Ci .* rocznie/)
})

test('zmiana kategorii z regułą przenosi wszystkie podobne operacje', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Operacje/ }).click()
  await page.getByPlaceholder(/Szukaj/).fill('pizzeria')
  const rows = page.locator('.txlist li')
  await expect(rows.first()).toBeVisible()
  await rows.first().getByLabel('Kategoria').selectOption('fun')
  await expect(page.locator('.ask')).toContainText('wszystkie podobne operacje')
  await page.getByRole('button', { name: 'Tak, zapisz regułę' }).click()
  await expect(page.getByText(/Zapisano regułę/)).toBeVisible()
  for (const select of await rows.getByLabel('Kategoria').all()) await expect(select).toHaveValue('fun')

  await page.getByRole('button', { name: /Reguły/ }).click()
  await expect(page.locator('.accounts li')).toContainText(/pizzeria.*Rozrywka/i)
})

test('kliknięcie kategorii w przeglądzie filtruje operacje', async ({ page }) => {
  await page.goto('/')
  await page.locator('.catbars li', { hasText: 'Transport' }).click()
  await expect(page.getByRole('combobox').first()).toHaveValue('transport')
  await expect(page.locator('.txlist li').first()).toContainText('Bolt')
})

test('usunięcie konta usuwa jego operacje', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Import/ }).click()
  page.once('dialog', d => d.accept())
  await page.locator('.accounts li', { hasText: 'PKO' }).getByRole('button', { name: 'Usuń' }).click()
  await expect(page.locator('.accounts li')).toHaveCount(2)
})
