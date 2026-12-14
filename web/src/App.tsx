import { useEffect, useState } from 'react'
import { api, setScopePerson } from './api'
import { monthName } from './format'
import { ImportView, Rules } from './ImportView'
import { Overview } from './Overview'
import { Questions } from './Questions'
import { Setup } from './Setup'
import { StatsView } from './StatsView'
import { Transactions } from './Transactions'
import type { Category, Household, MonthTrend } from './types'

type Tab = 'overview' | 'stats' | 'questions' | 'transactions' | 'import' | 'rules' | 'settings'
const TABS: [Tab, string][] = [['overview', '📊 Przegląd'], ['stats', '📈 Statystyki'], ['questions', '❓ Do wyjaśnienia'], ['transactions', '🧾 Operacje'], ['import', '📥 Import'], ['rules', '🏷️ Reguły'], ['settings', '⚙️ Ustawienia']]

export default function App() {
  const [months, setMonths] = useState<MonthTrend[] | null>(null)
  const [categories, setCategories] = useState<Category[]>([])
  const [sel, setSel] = useState<{ y: number; m: number } | null>(null)
  const [tab, setTab] = useState<Tab>('overview')
  const [category, setCategory] = useState('')
  const [version, setVersion] = useState(0)
  const [household, setHousehold] = useState<Household | null>(null)
  const [person, setPerson] = useState('')
  const [open, setOpen] = useState(0)

  useEffect(() => { api.categories().then(setCategories) }, [])
  useEffect(() => { api.household().then(setHousehold) }, [version])
  // Ustawiane w trakcie renderowania: efekty dzieci (Przegląd, Operacje) uruchamiają się przed efektami rodzica
  setScopePerson(person || null)
  useEffect(() => { api.questions().then(q => setOpen(q.length)) }, [version, person])
  useEffect(() => {
    api.months().then(list => {
      setMonths(list)
      if (list.length === 0) { setTab('import'); setSel(null) }
      else setSel(s => s && list.some(x => x.year === s.y && x.month === s.m) ? s : { y: list[list.length - 1].year, m: list[list.length - 1].month })
    })
  }, [version, person])

  const idx = months && sel ? months.findIndex(x => x.year === sel.y && x.month === sel.m) : -1
  const go = (d: number) => { if (months && months[idx + d]) setSel({ y: months[idx + d].year, m: months[idx + d].month }) }

  if (!household) return <div className="app"><p className="muted">Ładowanie…</p></div>
  if (!household.configured) return (
    <div className="app">
      <header><h1>💰 Budżet</h1></header>
      <main><Setup household={household} onSaved={() => { setVersion(v => v + 1); setTab('import') }} /></main>
    </div>
  )
  const family = household.mode === 'Family'
  const view = `${version}-${person}`

  return (
    <div className="app">
      <header>
        <h1>💰 Budżet</h1>
        {sel && months && <div className="month-nav">
          <button aria-label="Poprzedni miesiąc" disabled={idx <= 0} onClick={() => go(-1)}>‹</button>
          <b>{monthName(sel.y, sel.m)}</b>
          <button aria-label="Następny miesiąc" disabled={idx >= months.length - 1} onClick={() => go(1)}>›</button>
        </div>}
        {family && <select className="person" aria-label="Czyj budżet" value={person} onChange={e => setPerson(e.target.value)}>
          <option value="">👨‍👩‍👧 Cała rodzina</option>
          {household.people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
        </select>}
      </header>
      <nav className="tabs">{TABS.map(([t, label]) =>
        <button key={t} className={tab === t ? 'active' : ''} onClick={() => setTab(t)}>{label}{t === 'questions' && open > 0 && <span className="badge">{open}</span>}</button>)}</nav>
      <main>
        {tab === 'overview' && (sel ? <Overview key={view} year={sel.y} month={sel.m} onPickMonth={(y, m) => setSel({ y, m })}
          onCategory={c => { setCategory(c); setTab('transactions') }} /> : <p className="muted">Najpierw wczytaj wyciąg w zakładce Import.</p>)}
        {tab === 'stats' && <StatsView key={view} categories={categories} onPickMonth={(y, m) => { setSel({ y, m }); setTab('overview') }}
          onCategory={c => { setCategory(c); setTab('transactions') }} />}
        {tab === 'questions' && <Questions key={person} categories={categories} onChanged={() => setVersion(v => v + 1)} />}
        {tab === 'transactions' && sel && <Transactions key={view} year={sel.y} month={sel.m} categories={categories} category={category} setCategory={setCategory} />}
        {tab === 'import' && <ImportView household={household} onDone={() => setVersion(v => v + 1)} />}
        {tab === 'rules' && <Rules categories={categories} />}
        {tab === 'settings' && <Setup key={version} household={household} onSaved={() => setVersion(v => v + 1)} />}
      </main>
      <footer>Dane zostają na tym komputerze · <a href="https://github.com/PawelOsinskii/budget-insights">kod na GitHubie</a></footer>
    </div>
  )
}
