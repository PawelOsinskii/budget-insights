import { expect, test } from '@playwright/test'

test('na telefonie przegląd mieści się w szerokości ekranu', async ({ page }) => {
  await page.goto('/')
  await expect(page.locator('.tile').first()).toBeVisible()
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)
  expect(overflow).toBeLessThanOrEqual(1)
  await expect(page.locator('.insights li').first()).toBeVisible()
})

test('na telefonie lista operacji pokazuje kwoty i kategorie', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Operacje/ }).click()
  const first = page.locator('.txlist li').first()
  await expect(first.locator('.amount')).toContainText('zł')
  await expect(first.getByLabel('Kategoria')).toBeVisible()
})

test('na telefonie statystyki: tabela przewija się w bok, strona nie', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Statystyki/ }).click()
  await expect(page.locator('table.heat')).toBeVisible()
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)
  expect(overflow).toBeLessThanOrEqual(1)
})
