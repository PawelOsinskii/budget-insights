import { useEffect, useState } from 'react'
import { api } from './api'
import { ClaudeCard } from './ClaudeCard'
import { money2 } from './format'
import type { Category, Question, SplitPart } from './types'

/** Pytania pokazywane partiami – przy pierwszym imporcie może ich być kilkaset. */
const PAGE = 30

const KIND: Record<Question['kind'], string> = { recurring: '🔁 Powtarza się', cash: '💵 Gotówka', unknown: '❔ Nieznana firma' }

/** Kolejka „Do wyjaśnienia”: na co poszła gotówka, co to za regularne przelewy, co to za firma. */
export function Questions({ categories, onChanged }: { categories: Category[]; onChanged: () => void }) {
  const [list, setList] = useState<Question[] | null>(null)
  const [done, setDone] = useState<string[]>([])
  const [shown, setShown] = useState(PAGE)
  const load = () => api.questions().then(setList)
  useEffect(() => { load() }, [])
  const expense = categories.filter(c => !c.income && c.id !== 'transfer' && c.id !== 'cash' && c.id !== 'other')

  const after = (msg: string) => { setDone(d => [msg, ...d].slice(0, 5)); load(); onChanged() }

  if (list === null) return <p className="muted">Wczytywanie…</p>
  return (<>
    <ClaudeCard categories={categories} onApplied={after} />
    <section className="card">
      <h2>❓ Do wyjaśnienia</h2>
      <p className="muted">Tu trafia to, czego aplikacja nie umie sama przypisać: gotówka, regularne przelewy do osób (np. BLIK)
        i nieznane firmy. Najpierw te, które najbardziej zmieniają obraz budżetu.</p>
      {done.length > 0 && <ul className="log">{done.map((d, i) => <li key={i}>{d}</li>)}</ul>}
      {list.length === 0 ? <p className="ok">✅ Wszystko wyjaśnione.</p> :
        <ul className="questions">{list.slice(0, shown).map(q => <QuestionCard key={q.key} q={q} categories={expense} onDone={after} />)}</ul>}
      {list.length > shown && <button className="link" onClick={() => setShown(s => s + PAGE)}>
        Pokaż kolejne ({Math.min(PAGE, list.length - shown)} z {list.length - shown} pozostałych)</button>}
    </section>
  </>)
}

function QuestionCard({ q, categories, onDone }: { q: Question; categories: Category[]; onDone: (msg: string) => void }) {
  const [categoryId, setCategoryId] = useState('')
  const [rule, setRule] = useState(q.kind !== 'cash')
  const [split, setSplit] = useState<SplitPart[] | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const name = (id: string) => { const c = categories.find(x => x.id === id); return c ? `${c.icon} ${c.name}` : id }

  async function run(f: () => Promise<unknown>, msg: string) {
    setBusy(true); setError('')
    try { await f(); onDone(msg) } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  const save = () => run(() => api.answer(q.transactionIds, categoryId, rule ? q.phrase : undefined, rule ? q.amount : undefined),
    `✅ ${q.title} → ${name(categoryId)}${rule ? ' (zapamiętane na przyszłość)' : ''}`)
  const saveSplit = () => run(() => api.split(q.transactionIds[0], split!), `✅ ${q.title} podzielona: ${split!.map(p => `${name(p.categoryId)} ${money2(p.amount)}`).join(', ')}`)
  const splitSum = split?.reduce((s, p) => s + (Number.isFinite(p.amount) ? p.amount : 0), 0) ?? 0

  return (
    <li className="question">
      <div className="qhead"><span className="kind">{KIND[q.kind]}</span><b>{money2(q.total)}</b></div>
      <h3>{q.title}</h3>
      <p className="muted">{q.detail}</p>
      {split === null ? <>
        <div className="row">
          <select aria-label="Na co" value={categoryId} onChange={e => setCategoryId(e.target.value)}>
            <option value="">– na co? –</option>
            {categories.map(c => <option key={c.id} value={c.id}>{c.icon} {c.name}</option>)}
          </select>
          <button className="primary" disabled={busy || !categoryId} onClick={save}>Zapisz</button>
        </div>
        <label className="check"><input type="checkbox" checked={rule} onChange={e => setRule(e.target.checked)} />
          Zapamiętaj: {q.amount ? <>każde „{q.phrase}” na {money2(q.amount)}</> : <>każde „{q.phrase}”</>} → ta kategoria</label>
        <div className="row">
          {q.kind === 'cash' && <button className="link" onClick={() => setSplit([{ categoryId: '', amount: q.total }, { categoryId: '', amount: 0 }])}>✂️ Podziel na kategorie</button>}
          <button className="link" disabled={busy} onClick={() => run(() => api.dismiss(q.key), `➖ ${q.title}: zostawione bez zmian`)}>Zostaw tak</button>
        </div>
      </> : <div className="split">
        {split.map((p, i) => <div className="row" key={i}>
          <select aria-label={`Część ${i + 1} – kategoria`} value={p.categoryId} onChange={e => setSplit(split.map((x, j) => j === i ? { ...x, categoryId: e.target.value } : x))}>
            <option value="">– kategoria –</option>
            {categories.map(c => <option key={c.id} value={c.id}>{c.icon} {c.name}</option>)}
          </select>
          <input aria-label={`Część ${i + 1} – kwota`} type="number" min="0" step="0.01" value={p.amount || ''}
            onChange={e => setSplit(split.map((x, j) => j === i ? { ...x, amount: Number(e.target.value) } : x))} />
          {split.length > 2 && <button className="link danger" onClick={() => setSplit(split.filter((_, j) => j !== i))}>✕</button>}
        </div>)}
        <p className={Math.abs(splitSum - q.total) < 0.005 ? 'ok' : 'muted'}>Razem {money2(splitSum)} z {money2(q.total)}</p>
        <div className="row">
          <button className="link" onClick={() => setSplit([...split, { categoryId: '', amount: Math.max(0, Math.round((q.total - splitSum) * 100) / 100) }])}>+ Część</button>
          <button className="primary" disabled={busy || split.some(p => !p.categoryId || !(p.amount > 0))} onClick={saveSplit}>Zapisz podział</button>
          <button className="link" onClick={() => setSplit(null)}>Anuluj</button>
        </div>
      </div>}
      {error && <p className="error">{error}</p>}
    </li>
  )
}
