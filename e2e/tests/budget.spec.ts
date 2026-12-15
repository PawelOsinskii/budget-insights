import { expect, test, type Page } from '@playwright/test'
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

// Testy idą po kolei na jednej bazie („dziś” = 14.12.2026, zakres 2 lata):
// ustawienie rodziny → import 4 wyciągów (w tym nakładające się) → przegląd → osoba → operacje → reguły → konta.
test.describe.configure({ mode: 'serial' })

const dir = mkdtempSync(join(tmpdir(), 'wyciagi-'))

/** Wygenerowane wyciągi fikcyjnej rodziny pobrane z aplikacji i zapisane jako zwykłe pliki do wgrania. */
async function sampleFiles(page: Page) {
  const files: Record<string, string> = {}
  for (const name of ['pko.pdf', 'mbank.csv', 'revolut.csv', 'millennium.csv']) {
    const res = await page.request.get(`/api/samples/${name}`)
    expect(res.ok()).toBeTruthy()
    files[name] = join(dir, name)
    writeFileSync(files[name], await res.body())
  }
  return files
}

/** Wyciąg mBank podzielony na dwa nakładające się pliki (wrzesień–październik w obu). */
function splitMbank(path: string) {
  const text = readFileSync(path, 'utf8')
  const lines = text.split('\n')
  const header = lines.slice(0, 5)
  const rows = lines.slice(5).filter(Boolean)
  const date = (l: string) => l.slice(0, 10)
  const a = join(dir, 'mbank-czesc1.csv'), b = join(dir, 'mbank-czesc2.csv')
  writeFileSync(a, [...header, ...rows.filter(l => date(l) <= '2026-10-15')].join('\n') + '\n')
  writeFileSync(b, [...header, ...rows.filter(l => date(l) >= '2026-09-01')].join('\n') + '\n')
  return [a, b]
}

async function importFiles(page: Page, account: string, person: string, files: string[]) {
  await page.getByRole('button', { name: /Import/ }).click()
  await page.getByLabel('Konto', { exact: true }).fill(account)
  const who = page.getByLabel('Czyje to konto')
  if (await who.isEnabled()) await who.selectOption({ label: person })
  await page.locator('input[type=file]').setInputFiles(files)
  await page.getByRole('button', { name: 'Wczytaj', exact: true }).click()
}

test('pierwsze uruchomienie: wybór budżetu rodzinnego i osób', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByRole('heading', { name: /czyj to budżet/ })).toBeVisible()
  await page.getByRole('radio', { name: /Rodzina/ }).click()
  await page.getByRole('button', { name: /Dalej/ }).click()
  await expect(page.getByText('Podaj imię każdej osoby')).toBeVisible()
  await page.getByLabel('Osoba 1').fill('Jan')
  await page.getByLabel('Osoba 2').fill('Maria')
  await expect(page.getByLabel('Zakres historii')).toHaveValue('2')
  await page.getByRole('button', { name: /Dalej/ }).click()
  await expect(page.getByRole('heading', { name: /Wgraj wyciągi/ })).toBeVisible()
  await expect(page.getByText('Jeszcze nic nie wczytano')).toBeVisible()
})

test('import 4 wyciągów dwóch osób: PDF, CSV, nakładające się pliki, stare operacje pominięte', async ({ page }) => {
  const f = await sampleFiles(page)
  await page.goto('/')
  await importFiles(page, 'PKO – Maria', 'Maria', [f['pko.pdf']])
  await expect(page.getByText(/pko\.pdf: dodano \d+ operacji/)).toBeVisible()
  await expect(page.getByText(/pko\.pdf: pominięto \d+ operacji starszych niż 14\.12\.2024/)).toBeVisible()

  await importFiles(page, 'mBank – Jan', 'Jan', splitMbank(f['mbank.csv']))
  await expect(page.getByText(/mbank-czesc1\.csv: dodano \d+ operacji/)).toBeVisible()
  await expect(page.getByText(/mbank-czesc2\.csv: dodano \d+ operacji, pominięto \d+ już wczytanych/)).toBeVisible()

  await importFiles(page, 'Revolut – Jan', 'Jan', [f['revolut.csv']])
  await expect(page.getByText(/revolut\.csv: dodano \d+ operacji, przelewy własne/)).toBeVisible()
  await importFiles(page, 'Millennium – Maria', 'Maria', [f['millennium.csv']])
  await expect(page.getByText(/millennium\.csv: dodano \d+ operacji/)).toBeVisible()

  // Ponowne wgranie tego samego pliku nie dubluje operacji
  await importFiles(page, 'PKO – Maria', 'Maria', [f['pko.pdf']])
  await expect(page.getByText(/pko\.pdf: dodano 0 operacji, pominięto \d+ już wczytanych/)).toBeVisible()
  await expect(page.locator('.accounts li')).toHaveCount(4)
  await expect(page.locator('.accounts li', { hasText: 'PKO – Maria' }).locator('.who')).toHaveText('Maria')
})

test('przegląd rodziny: obie pensje, przelewy między małżonkami nie liczą się', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Przegląd/ }).click()
  await expect(page.locator('.month-nav b')).toHaveText(/listopad 2026/i)
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).toContainText('14')
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).toContainText('650')

  const tips = page.locator('.insights li')
  await expect(tips.filter({ hasText: 'Restauracje i kawiarnie' })).toContainText('względem średniej')
  await expect(tips.filter({ hasText: 'Zabka Warszawa' })).toContainText('razy w miesiącu')
  await expect(page.getByRole('img', { name: 'Wpływy i wydatki w kolejnych miesiącach' })).toBeVisible()

  await page.getByRole('button', { name: 'Poprzedni miesiąc' }).click()
  await expect(page.locator('.month-nav b')).toHaveText(/październik 2026/i)
})

test('filtr osoby: budżet samej Marii', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Czyj budżet').selectOption({ label: 'Maria' })
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).toContainText('6')
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).toContainText('200')
  await expect(page.locator('.tile', { hasText: 'Wpływy' })).not.toContainText('14')
  await page.getByRole('button', { name: /Operacje/ }).click()
  await expect(page.locator('.txlist li', { hasText: 'Netflix' })).toHaveCount(0)
  await expect(page.locator('.txlist li', { hasText: 'HBO' }).first()).toBeVisible()
})

test('dwie identyczne kawy tego samego dnia zostają dwiema operacjami', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Operacje/ }).click()
  await page.getByPlaceholder(/Szukaj/).fill('Z1111')
  await expect(page.locator('.txlist li')).toHaveCount(2)
})

test('do wyjaśnienia: cotygodniowa gotówka to korepetycje – reguła z kwotą', async ({ page }) => {
  await page.goto('/')
  const tab = page.getByRole('button', { name: /Do wyjaśnienia/ })
  await expect(tab.locator('.badge')).toBeVisible()
  await tab.click()
  const card = page.locator('.question', { hasText: 'Co tydzień wypłata gotówki 200,00 zł' })
  await expect(card).toContainText('Co to jest?')
  await card.getByLabel('Na co').selectOption('education')
  await expect(card.getByText(/Zapamiętaj: każde „bankomat pko” na 200,00/)).toBeVisible()
  await card.getByRole('button', { name: 'Zapisz' }).click()
  await expect(page.getByText(/→ 📚 Edukacja i korepetycje \(zapamiętane na przyszłość\)/)).toBeVisible()
  await expect(card).toHaveCount(0)

  await page.getByRole('button', { name: /Przegląd/ }).click()
  await expect(page.locator('.catbars li', { hasText: 'Edukacja i korepetycje' })).toContainText('800')
})

test('do wyjaśnienia: BLIK do osoby – „Zostaw tak” nie pyta drugi raz', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Do wyjaśnienia/ }).click()
  const card = page.locator('.question', { hasText: 'Anna Nowak' })
  await card.getByRole('button', { name: 'Zostaw tak' }).click()
  await expect(card).toHaveCount(0)
  await page.reload()
  await page.getByRole('button', { name: /Do wyjaśnienia/ }).click()
  await expect(page.locator('.question', { hasText: 'Anna Nowak' })).toHaveCount(0)
})

test('statystyki: lipcowe wakacje jako nietypowy miesiąc, mapa cieplna, osoby i plan oszczędzania', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Statystyki/ }).click()
  const anomalies = page.locator('.card', { hasText: 'Miesiące odbiegające od normy' })
  await expect(anomalies.locator('li', { hasText: 'lipiec 2026' })).toContainText('Podróże')
  await expect(page.locator('table.heat tbody tr')).not.toHaveCount(0)
  await expect(page.locator('table.heat thead th')).toHaveCount(14)   // kategoria + 12 miesięcy + średnio
  await expect(page.locator('.person h3')).toHaveText([/Jan/, /Maria/])

  const plan = page.locator('.card.plan')
  await expect(plan).toContainText('Razem: 0 zł rocznie')
  await plan.locator('li', { hasText: 'Rezygnuję z: Netflix.com' }).getByRole('checkbox').check()
  await expect(plan.locator('.plan-total')).toContainText('588 zł rocznie')
  await page.reload()
  await page.getByRole('button', { name: /Statystyki/ }).click()
  await expect(page.locator('.card.plan .plan-total')).toContainText('588 zł rocznie')

  // Klik w nietypowy miesiąc przenosi do jego przeglądu
  await anomalies.getByRole('button', { name: 'lipiec 2026' }).click()
  await expect(page.locator('.month-nav b')).toHaveText(/lipiec 2026/i)
})

test('prognoza oszczędności: koniec kredytu podnosi tempo, cel, nowa rata, jednorazowe wakacje', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Statystyki/ }).click()
  const card = page.locator('.card.forecast')
  await expect(card).toContainText('Typowo odkładacie')
  await expect(card.locator('svg[aria-label="Oszczędności narastająco – prognoza"]')).toBeVisible()

  await card.getByLabel('Tempo z ostatnich').selectOption('12')
  await expect(card.locator('li', { hasText: 'Booking' })).toContainText('3200')   // lipcowe wakacje pominięte w tempie

  await card.getByLabel(/Ostatnia rata – Santander/).fill('2027-08')
  await expect(card.locator('.rows li', { hasText: 'koniec: Santander Consumer Bank' })).toContainText('+1150')
  await expect(card.locator('.rows li', { hasText: 'koniec: Santander' })).toContainText('od września 2027')

  await card.getByLabel('Cel').fill('80000')
  await card.getByLabel('Cel').press('Enter')
  await expect(card.locator('.result')).toContainText('Cel 80 000 zł')

  await card.getByPlaceholder('np. rata za laptop').fill('Rata za laptop')
  await card.getByLabel('Kwota miesięczna').fill('250')
  await card.getByLabel('Od', { exact: true }).fill('2027-02')
  await card.getByRole('button', { name: '+ Dodaj ratę' }).click()
  await expect(card.locator('.rows li', { hasText: 'początek: Rata za laptop' })).toContainText('-250')

  await page.reload()
  await page.getByRole('button', { name: /Statystyki/ }).click()
  await expect(page.locator('.card.forecast').getByLabel(/Ostatnia rata – Santander/)).toHaveValue('2027-08')
  await page.locator('.card.forecast .rows li', { hasText: 'Rata za laptop' }).getByRole('button', { name: 'Usuń' }).click()
  await expect(page.locator('.card.forecast')).not.toContainText('Rata za laptop')
})

test('rozpoznaj z Claude: polecenie bez kwot, wklejona odpowiedź, podgląd z poprawką, reguły', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write'])
  await page.goto('/')
  await page.getByRole('button', { name: /Do wyjaśnienia/ }).click()
  const card = page.locator('.card.claude')
  await expect(card.locator('.pick li')).toHaveCount(3)
  await card.getByRole('button', { name: /Kopiuj polecenie/ }).click()
  const prompt = await card.getByLabel('Polecenie dla Claude').inputValue()
  expect(prompt).not.toContain('zł')
  const id = (name: string) => prompt.split('\n').find(l => l.includes(name))!.split(':')[0]

  // Odpowiedź „od Claude”: piekarnia pewna, ceramika niepewna (domyślnie odznaczona), kwiaciarnia – „nie wiem”
  await card.getByLabel('Odpowiedź Claude').fill(`Proszę:\n\`\`\`json\n[
    {"id": ${id('Smaki')}, "category": "groceries", "name": "piekarnia", "confidence": "high"},
    {"id": ${id('Glinka')}, "category": "fun", "name": "pracownia glinka", "confidence": "low"},
    {"id": ${id('Rozany')}, "category": "other", "confidence": "low"}]\n\`\`\``)
  await card.getByRole('button', { name: /Pokaż podgląd/ }).click()
  const rows = card.locator('.preview li')
  await expect(rows).toHaveCount(3)
  await expect(rows.filter({ hasText: 'Rozany' }).getByRole('checkbox')).toBeChecked()   // „nie wiem” – nie pytaj więcej
  const ceramics = rows.filter({ hasText: 'Glinka' })
  await expect(ceramics).toContainText('niepewne')
  await expect(ceramics.getByRole('checkbox')).not.toBeChecked()
  // Poprawka: ceramika to zajęcia dziecka
  await ceramics.getByRole('checkbox').check()
  await ceramics.getByRole('combobox').selectOption('kids')
  await card.getByRole('button', { name: /Zapisz jako reguły \(3\)/ }).click()
  await expect(page.getByText('Zapisano 2 reguły z rozpoznania Claude')).toBeVisible()
  await expect(card.locator('.pick li')).toHaveCount(0)

  await page.getByRole('button', { name: /Reguły/ }).click()
  await expect(page.locator('.accounts li', { hasText: 'pracownia glinka' })).toContainText('Dzieci')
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
  await expect(page.locator('.accounts li', { hasText: 'pizzeria' })).toContainText(/Rozrywka/)
  await expect(page.locator('.accounts li', { hasText: 'bankomat pko' })).toContainText(/na 200,00 zł → 📚 Edukacja/)
})

test('kliknięcie kategorii w przeglądzie filtruje operacje', async ({ page }) => {
  await page.goto('/')
  await page.locator('.catbars li', { hasText: 'Transport' }).click()
  await expect(page.getByLabel('Filtr kategorii')).toHaveValue('transport')
  await expect(page.locator('.txlist li').first()).toContainText('Bolt')
})

test('usunięcie konta usuwa jego operacje', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Import/ }).click()
  page.once('dialog', d => d.accept())
  await page.locator('.accounts li', { hasText: 'PKO – Maria' }).getByRole('button', { name: 'Usuń' }).click()
  await expect(page.locator('.accounts li')).toHaveCount(3)
})
