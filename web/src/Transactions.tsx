import { useEffect, useState } from 'react'
import { api } from './api'
import { day, money2 } from './format'
import type { Category, Tx } from './types'

export function Transactions({ year, month, categories, category, setCategory }: {
  year: number; month: number; categories: Category[]; category: string; setCategory: (c: string) => void
}) {
  const [q, setQ] = useState('')
  const [list, setList] = useState<Tx[] | null>(null)
  const [ask, setAsk] = useState<{ tx: Tx; categoryId: string; phrase: string } | null>(null)
  const [info, setInfo] = useState('')
  const load = () => api.transactions({ year, month, category, q }).then(setList)
  useEffect(() => { load() }, [year, month, category, q]) // eslint-disable-line react-hooks/exhaustive-deps
  const cat = (id: string) => categories.find(c => c.id === id)

  async function change(tx: Tx, categoryId: string) {
    const { phrase } = await api.suggestedRule(tx.id)
    setAsk({ tx, categoryId, phrase })
  }
  async function save(withRule: boolean) {
    if (!ask) return
    await api.setCategory(ask.tx.id, ask.categoryId, withRule ? ask.phrase : undefined)
    setInfo(withRule ? `Zapisano regułę „${ask.phrase}” → ${cat(ask.categoryId)?.name}. Podobne operacje zmieniły kategorię.` : 'Zmieniono kategorię tej operacji.')
    setAsk(null)
    load()
  }

  const total = (list ?? []).filter(t => !t.isTransfer).reduce((a, t) => a + t.amount, 0)
  return (
    <section className="card">
      <div className="filters">
        <input type="search" placeholder="Szukaj: np. żabka, uber…" value={q} onChange={e => setQ(e.target.value)} />
        <select aria-label="Filtr kategorii" value={category} onChange={e => setCategory(e.target.value)}>
          <option value="">Wszystkie kategorie</option>
          {categories.map(c => <option key={c.id} value={c.id}>{c.icon} {c.name}</option>)}
        </select>
      </div>
      {info && <p className="ok">{info}</p>}
      {ask && <div className="ask">
        <p>Zmienić też <b>wszystkie podobne operacje</b> („{ask.tx.counterparty || ask.tx.description}”) na {cat(ask.categoryId)?.icon} {cat(ask.categoryId)?.name}?</p>
        <label>Reguła: gdy opis zawiera <input value={ask.phrase} onChange={e => setAsk({ ...ask, phrase: e.target.value })} /></label>
        <div className="row">
          <button className="primary" onClick={() => save(true)} disabled={ask.phrase.trim().length < 3}>Tak, zapisz regułę</button>
          <button onClick={() => save(false)}>Tylko ta operacja</button>
          <button className="link" onClick={() => setAsk(null)}>Anuluj</button>
        </div>
      </div>}
      {list === null ? <p className="muted">Wczytywanie…</p> : list.length === 0 ? <p className="muted">Brak operacji.</p> : <>
        <p className="muted">{list.length} operacji · razem {money2(total)}</p>
        <ul className="txlist">
          {list.map(t => <li key={t.id} className={t.isTransfer ? 'transfer' : ''}>
            <span className="date">{day(t.date)}</span>
            <span className="desc"><b>{t.counterparty || t.description}</b>{t.counterparty && <small>{t.description}</small>}<small>{t.account}</small>{t.parts && <small className="parts">✂️ {t.parts.map(p => `${cat(p.categoryId)?.icon ?? ''} ${money2(p.amount)}`).join(' + ')}</small>}</span>
            <select aria-label="Kategoria" value={t.categoryId} onChange={e => change(t, e.target.value)}>
              {categories.map(c => <option key={c.id} value={c.id}>{c.icon} {c.name}</option>)}
            </select>
            <span className={`amount ${t.amount >= 0 ? 'good' : ''}`}>{money2(t.amount)}{t.currency !== 'PLN' && <small> {t.currency}</small>}</span>
          </li>)}
        </ul>
      </>}
    </section>
  )
}
