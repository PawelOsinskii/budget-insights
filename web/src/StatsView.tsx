import { useEffect, useState } from 'react'
import { api } from './api'
import { money, monthName, monthShort, percent, signed } from './format'
import { ForecastCard } from './ForecastCard'
import { Tile } from './Overview'
import type { Category, Plan, Stats } from './types'

/** Statystyki 12 miesięcy: nietypowe miesiące, mapa cieplna, ranking, osoby i plan oszczędzania. */
export function StatsView({ categories, onPickMonth, onCategory }: {
  categories: Category[]; onPickMonth: (y: number, m: number) => void; onCategory: (id: string) => void
}) {
  const [data, setData] = useState<Stats | null>(null)
  const [error, setError] = useState('')
  const [planVersion, setPlanVersion] = useState(0)
  useEffect(() => { api.stats().then(setData, e => setError(e.message)) }, [])
  if (error) return <p className="error">{error}</p>
  if (!data) return <p className="muted">Wczytywanie…</p>
  const s = data.stats
  if (s.months.length === 0) return <p className="muted">Najpierw wczytaj wyciągi w zakładce Import.</p>
  const icon = (id: string) => categories.find(c => c.id === id)?.icon ?? ''
  const nameOf = (id: string) => categories.find(c => c.id === id)?.name ?? id
  const first = s.months[0], last = s.months[s.months.length - 1]

  return (
    <>
      <p className="muted">Ostatnie {s.months.length} mies.: {monthName(first.year, first.month)} – {monthName(last.year, last.month)}</p>
      <section className="tiles">
        <Tile label="Średnio wydatki / mies." value={money(s.averageExpenses)} />
        <Tile label="Średnio wpływy / mies." value={money(s.averageIncome)} />
        <Tile label="Średnio zostaje / mies." value={signed(s.averageBalance)} tone={s.averageBalance >= 0 ? 'good' : 'bad'} />
        <Tile label="Rocznie zostaje" value={signed(s.averageBalance * 12)} tone={s.averageBalance >= 0 ? 'good' : 'bad'} />
        {s.depositsNet !== 0 && <Tile label={`W tym na lokaty (netto, ${s.months.length} mies.)`} value={signed(s.depositsNet)} />}
      </section>

      <section className="card">
        <h2>⚠️ Miesiące odbiegające od normy</h2>
        {s.anomalies.length === 0 ? <p className="muted">Żaden miesiąc nie odbiega wyraźnie (o 25% i 500 zł) od typowego.</p> :
          <ul className="anomalies">{s.anomalies.map(a => <li key={`${a.year}-${a.month}`}>
            <button className="link" onClick={() => onPickMonth(a.year, a.month)}><b>{monthName(a.year, a.month)}</b></button>
            <span> – wydatki {money(a.expenses)}, typowo {money(a.typical)} (<b className="bad">+{a.percent}%</b>). Głównie: </span>
            {a.causes.map((c, i) => <span key={c.categoryId}>{i > 0 && ', '}{c.icon} {c.name} <b>+{money(c.extra)}</b></span>)}
          </li>)}</ul>}
      </section>

      <Heatmap data={data} onCategory={onCategory} />

      <section className="card">
        <h2>🏆 Na co idzie najwięcej</h2>
        <p className="muted">Średnio miesięcznie; trend – ostatnie 3 miesiące wobec 3 wcześniejszych.</p>
        <ol className="ranking">{s.heat.slice(0, 10).map(h => <li key={h.categoryId}>
          <span className="what">
            <button className="link" onClick={() => onCategory(h.categoryId)}>{h.icon} {h.name}</button>
            <small className={h.trendPercent > 10 ? 'bad' : h.trendPercent < -10 ? 'good' : 'muted'}>
              {h.trendPercent > 0 ? '▲' : h.trendPercent < 0 ? '▼' : '•'} {h.trendPercent === 0 ? 'bez zmian' : `${Math.abs(h.trendPercent)}%`}
              <span className="muted"> · {percent(h.monthlyAverage / Math.max(1, s.averageExpenses))} wydatków</span>
            </small>
          </span>
          <b>{money(h.monthlyAverage)}</b>
        </li>)}</ol>
      </section>

      {data.people.length > 0 && <section className="card">
        <h2>👨‍👩‍👧 Kto na co wydaje</h2>
        <p className="muted">Średnio miesięcznie, z kont każdej osoby (bez przelewów między wami).</p>
        <div className="people">{data.people.map(p => <div key={p.name} className="person">
          <h3>{p.name} <b>{money(p.expenses)}</b></h3>
          <ul>{p.categories.slice(0, 5).map(c => <li key={c.categoryId}><span>{icon(c.categoryId)} {nameOf(c.categoryId)}</span><b>{money(c.amount)}</b></li>)}</ul>
        </div>)}</div>
      </section>}

      <SavingsPlanCard onChange={() => setPlanVersion(v => v + 1)} />
      <ForecastCard planVersion={planVersion} />
    </>
  )
}

function Heatmap({ data, onCategory }: { data: Stats; onCategory: (id: string) => void }) {
  const s = data.stats
  return (
    <section className="card">
      <h2>🗓️ Kategorie miesiąc po miesiącu</h2>
      <p className="muted">Im ciemniej, tym więcej w tej kategorii (osobno w każdym wierszu; stałe kwoty – jasno). ★ – miesiąc rekordowy.</p>
      <div className="heat-wrap">
        <table className="heat">
          <thead><tr><th scope="col">Kategoria</th>{s.months.map(m => <th scope="col" key={`${m.year}-${m.month}`}>{monthShort(m.year, m.month)}<br /><small>{String(m.year).slice(2)}</small></th>)}<th scope="col">Średnio</th></tr></thead>
          <tbody>{s.heat.map(h => {
            const max = Math.max(...h.values), min = Math.min(...h.values)
            // Stała kwota co miesiąc (np. abonament) – jasne tło i bez gwiazdki rekordu
            const flat = max - min <= max * 0.1
            return <tr key={h.categoryId}>
              <th scope="row"><button className="link" onClick={() => onCategory(h.categoryId)}>{h.icon} {h.name}</button></th>
              {h.values.map((v, i) => {
                const p = v <= 0 ? 0 : flat ? 20 : Math.round(15 + (v - min) / (max - min) * 70)
                return <td key={i} title={`${h.name}, ${monthName(s.months[i].year, s.months[i].month)}: ${money(v)}`}
                  style={{ background: `color-mix(in srgb, var(--series-1) ${p}%, transparent)` }} className={p > 60 ? 'dark' : ''}>
                  {v > 0 ? short(v) : '–'}{!flat && i === h.maxIndex && v > 0 && ' ★'}
                </td>
              })}
              <td className="avg">{money(h.monthlyAverage)}</td>
            </tr>
          })}</tbody>
        </table>
      </div>
    </section>
  )
}

const short = (v: number) => v >= 1000 ? `${(v / 1000).toLocaleString('pl-PL', { maximumFractionDigits: 1 })} tys.` : Math.round(v).toLocaleString('pl-PL')

function SavingsPlanCard({ onChange }: { onChange: () => void }) {
  const [plan, setPlan] = useState<Plan | null>(null)
  const [busy, setBusy] = useState(false)
  useEffect(() => { api.plan().then(setPlan) }, [])
  if (!plan) return null
  const toggle = async (key: string, chosen: boolean) => {
    setBusy(true)
    setPlan(p => p && { ...p, items: p.items.map(i => i.key === key ? { ...i, chosen: !chosen } : i) })
    try { setPlan(await (chosen ? api.unchoose(key) : api.choose(key))); onChange() }
    catch { api.plan().then(setPlan) }
    finally { setBusy(false) }
  }
  return (
    <section className="card plan">
      <h2>🐷 Plan oszczędzania</h2>
      <p className="muted">Zaznacz, na co się umawiacie. Kwoty liczone z waszych danych.</p>
      <div className="plan-total">Razem: <b className="good">{money(plan.chosenYearly)} rocznie</b> <span className="muted">({money(plan.chosenMonthly)} miesięcznie)</span></div>
      {plan.items.length === 0 ? <p className="muted">Brak propozycji – za mało danych.</p> :
        <ul>{plan.items.map(i => <li key={i.key} className={i.chosen ? 'chosen' : ''}>
          <label className="check"><input type="checkbox" checked={i.chosen} disabled={busy} onChange={() => toggle(i.key, i.chosen)} />
            <span><b>{i.title}</b><small className="muted">{i.detail}</small></span></label>
          <b className="good">{money(i.yearly)}/rok</b>
        </li>)}</ul>}
    </section>
  )
}
