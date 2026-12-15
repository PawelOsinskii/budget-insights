async function call<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, init)
  if (!res.ok) {
    const body = await res.json().catch(() => null) as { error?: string } | null
    throw new Error(body?.error ?? `Błąd serwera (${res.status})`)
  }
  return res.status === 204 ? (undefined as T) : res.json() as Promise<T>
}
const json = (method: string, body: unknown): RequestInit => ({ method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })

import type { Account, Category, ImportResponse, MonthTrend, MonthView, Rule, Tx, CsvMapping, Household, Mode, Question, SplitPart, Stats, Plan, Forecast, MerchantInfo, ParseResponse } from './types'

/** Wybrana osoba (null = cała rodzina) – dokładana do zapytań o przegląd i operacje. */
let person: string | null = null
export const setScopePerson = (id: string | null) => { person = id }
const scoped = (url: string) => person ? url + (url.includes('?') ? '&' : '?') + 'person=' + person : url

export const api = {
  categories: () => call<Category[]>('/api/categories'),
  household: () => call<Household>('/api/household'),
  saveHousehold: (mode: Mode, yearsLimit: number, people: { id?: string; name: string }[]) =>
    call<{ removedOld: number }>('/api/household', json('PUT', { mode, yearsLimit, people })),
  months: () => call<MonthTrend[]>(scoped('/api/months')),
  month: (y: number, m: number) => call<MonthView>(scoped(`/api/months/${y}/${m}`)),
  transactions: (p: { year?: number; month?: number; category?: string; q?: string }) =>
    call<Tx[]>(scoped('/api/transactions?' + new URLSearchParams(Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => [k, String(v)])))),
  setCategory: (id: string, categoryId: string, rulePhrase?: string) => call<Tx>(`/api/transactions/${id}/category`, json('PUT', { categoryId, rulePhrase })),
  suggestedRule: (id: string) => call<{ phrase: string }>(`/api/transactions/${id}/suggested-rule`),
  stats: () => call<Stats>(scoped('/api/stats')),
  plan: () => call<Plan>(scoped('/api/plan')),
  choose: (key: string) => call<Plan>(scoped('/api/plan'), json('POST', { key })),
  unchoose: (key: string) => call<Plan>(scoped('/api/plan?key=' + encodeURIComponent(key)), { method: 'DELETE' }),
  forecast: () => call<Forecast>(scoped('/api/forecast')),
  forecastSettings: (s: Forecast['settings']) => call<Forecast>(scoped('/api/forecast/settings'), json('PUT', s)),
  forecastOneOff: (transactionId: string, included: boolean) => call<Forecast>(scoped('/api/forecast/oneoff'), json('PUT', { transactionId, included })),
  fixedEnd: (key: string, end: string | null) => call<Forecast>(scoped('/api/forecast/fixed'), json('PUT', { key, end })),
  addFixed: (f: { name: string; monthly: number; start: string | null; end: string | null }) => call<Forecast>(scoped('/api/forecast/fixed'), json('POST', f)),
  removeFixed: (key: string) => call<Forecast>(scoped('/api/forecast/fixed?key=' + encodeURIComponent(key)), { method: 'DELETE' }),
  unknownMerchants: () => call<MerchantInfo[]>(scoped('/api/claude/merchants')),
  claudePrompt: (phrases: string[]) => call<{ prompt: string }>(scoped('/api/claude/prompt'), json('POST', { phrases })),
  claudeParse: (phrases: string[], answer: string) => call<ParseResponse>(scoped('/api/claude/parse'), json('POST', { phrases, answer })),
  claudeApply: (items: { phrase: string; categoryId: string }[]) => call<{ rules: number; skipped: number }>('/api/claude/apply', json('POST', { items })),
  questions: () => call<Question[]>(scoped('/api/questions')),
  answer: (transactionIds: string[], categoryId: string, rulePhrase?: string, ruleAmount?: number | null) =>
    call<{ updated: number }>('/api/questions/answer', json('POST', { transactionIds, categoryId, rulePhrase, ruleAmount })),
  dismiss: (key: string) => call<void>('/api/questions/dismiss', json('POST', { key })),
  split: (id: string, parts: SplitPart[]) => call<Tx>(`/api/transactions/${id}/split`, json('PUT', { parts })),
  accounts: () => call<Account[]>('/api/accounts'),
  deleteAccount: (a: string) => call<{ removed: number }>(`/api/accounts/${encodeURIComponent(a)}`, { method: 'DELETE' }),
  rules: () => call<Rule[]>('/api/rules'),
  addRule: (phrase: string, categoryId: string) => call<Rule>('/api/rules', json('POST', { phrase, categoryId })),
  deleteRule: (id: number) => call<void>(`/api/rules/${id}`, { method: 'DELETE' }),
  demo: () => call<{ added: number }>('/api/demo', { method: 'POST' }),
  savings: (category: string, percent: number) => call<{ yearly: number }>(scoped(`/api/savings?category=${category}&percent=${percent}`)),
  import: (file: File, account: string, personId: string | null, mapping?: CsvMapping) => {
    const form = new FormData()
    form.append('file', file)
    form.append('account', account)
    if (personId) form.append('personId', personId)
    if (mapping) form.append('mapping', JSON.stringify(mapping))
    return call<ImportResponse>('/api/import', { method: 'POST', body: form })
  },
}
