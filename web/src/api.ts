async function call<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, init)
  if (!res.ok) {
    const body = await res.json().catch(() => null) as { error?: string } | null
    throw new Error(body?.error ?? `Błąd serwera (${res.status})`)
  }
  return res.status === 204 ? (undefined as T) : res.json() as Promise<T>
}
const json = (method: string, body: unknown): RequestInit => ({ method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })

import type { Account, Category, ImportResponse, MonthTrend, MonthView, Rule, Tx, CsvMapping } from './types'

export const api = {
  categories: () => call<Category[]>('/api/categories'),
  months: () => call<MonthTrend[]>('/api/months'),
  month: (y: number, m: number) => call<MonthView>(`/api/months/${y}/${m}`),
  transactions: (p: { year?: number; month?: number; category?: string; q?: string }) =>
    call<Tx[]>('/api/transactions?' + new URLSearchParams(Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => [k, String(v)]))),
  setCategory: (id: string, categoryId: string, rulePhrase?: string) => call<Tx>(`/api/transactions/${id}/category`, json('PUT', { categoryId, rulePhrase })),
  suggestedRule: (id: string) => call<{ phrase: string }>(`/api/transactions/${id}/suggested-rule`),
  accounts: () => call<Account[]>('/api/accounts'),
  deleteAccount: (a: string) => call<{ removed: number }>(`/api/accounts/${encodeURIComponent(a)}`, { method: 'DELETE' }),
  rules: () => call<Rule[]>('/api/rules'),
  addRule: (phrase: string, categoryId: string) => call<Rule>('/api/rules', json('POST', { phrase, categoryId })),
  deleteRule: (id: number) => call<void>(`/api/rules/${id}`, { method: 'DELETE' }),
  demo: () => call<{ added: number }>('/api/demo', { method: 'POST' }),
  savings: (category: string, percent: number) => call<{ yearly: number }>(`/api/savings?category=${category}&percent=${percent}`),
  import: (file: File, account: string, mapping?: CsvMapping) => {
    const form = new FormData()
    form.append('file', file)
    form.append('account', account)
    if (mapping) form.append('mapping', JSON.stringify(mapping))
    return call<ImportResponse>('/api/import', { method: 'POST', body: form })
  },
}
