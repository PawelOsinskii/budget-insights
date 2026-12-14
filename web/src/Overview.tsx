import { useEffect, useState } from 'react'
import { api } from './api'
import { BalanceLine, DailyBars, TrendBars } from './charts'
import { day, money, money2, monthName, monthShort, percent, signed } from './format'
import type { MonthView } from './types'

export function Overview({ year, month, onPickMonth, onCategory }: {
  year: number; month: number; onPickMonth: (y: number, m: number) => void; onCategory: (id: string) => void
}) {
  const [view, setView] = useState<MonthView | null>(null)
  const [error, setError] = useState('')
  useEffect(() => { api.month(year, month).then(setView, e => setError(e.message)) }, [year, month])
  if (error) return <p className="error">{error}</p>
  if (!view) return <p className="muted">Wczytywanie…</p>
  const s = view.summary
  const maxCat = Math.max(1, ...s.categories.map(c => c.amount))
  const trend = view.trend.slice(-12)

  return (
    <>
      <section className="tiles">
        <Tile label="Wpływy" value={money(s.income)} />
        <Tile label="Wydatki" value={money(s.expenses)} />
        <Tile label="Bilans miesiąca" value={signed(s.balance)} tone={s.balance >= 0 ? 'good' : 'bad'}
          note={s.balance >= 0 ? '✓ na plusie' : '⚠ na minusie'} />
        <Tile label="Odkładasz" value={s.income > 0 ? percent(Math.max(0, s.savingsRate)) : '–'} note="wpływów" />
      </section>

      {view.insights.length > 0 && <section className="card">
        <h2>💡 Gdzie oszczędzić</h2>
        <ul className="insights">
          {view.insights.map((i, n) => <li key={n} className={i.categoryId ? 'clickable' : ''} onClick={() => i.categoryId && onCategory(i.categoryId)}>
            <div><b>{i.title}</b><p>{i.detail}</p></div>
            <span className="saving">do {money(i.yearlySaving)}<small>rocznie</small></span>
          </li>)}
        </ul>
      </section>}

      <div className="grid2">
        <section className="card">
          <h2>Wydatki według kategorii – {monthName(year, month)}</h2>
          {s.categories.length === 0 ? <p className="muted">Brak wydatków w tym miesiącu.</p> :
            <ul className="catbars">
              {s.categories.map(c => <li key={c.categoryId} onClick={() => onCategory(c.categoryId)} title={`${c.count} operacji · ${percent(c.share)} wydatków`}>
                <span className="name">{c.icon} {c.name}</span>
                <span className="track"><span className="fill" style={{ width: `${(c.amount / maxCat) * 100}%` }} /></span>
                <span className="val">{money(c.amount)} <small>{percent(c.share)}</small></span>
              </li>)}
            </ul>}
        </section>
        <section className="card">
          <h2>Wpływy i wydatki – ostatnie miesiące</h2>
          <TrendBars data={trend.map(t => ({ key: `${t.year}-${t.month}`, label: monthShort(t.year, t.month), income: t.income, expenses: t.expenses }))}
            active={`${year}-${month}`} onPick={k => { const [y, m] = k.split('-').map(Number); onPickMonth(y, m) }} />
          <table className="mini">
            <thead><tr><th>Miesiąc</th><th>Wpływy</th><th>Wydatki</th><th>Bilans</th></tr></thead>
            <tbody>{trend.slice(-6).reverse().map(t => <tr key={`${t.year}-${t.month}`}>
              <td>{monthName(t.year, t.month)}</td><td>{money(t.income)}</td><td>{money(t.expenses)}</td>
              <td className={t.balance >= 0 ? 'good' : 'bad'}>{signed(t.balance)}</td></tr>)}</tbody>
          </table>
        </section>
      </div>

      <div className="grid2">
        <section className="card">
          <h2>Wydatki dzień po dniu</h2>
          <DailyBars label="Wydatki dzień po dniu" data={s.days.map(d => ({ key: d.date, label: day(d.date), value: d.expenses, tip: `Wydatki: ${money2(d.expenses)}` }))} />
        </section>
        <section className="card">
          <h2>Bilans narastająco w miesiącu</h2>
          <BalanceLine label="Bilans narastająco" data={s.days.map(d => ({ key: d.date, label: day(d.date), value: d.cumulativeBalance }))} />
        </section>
      </div>

      <div className="grid2">
        <section className="card">
          <h2>🔁 Stałe płatności</h2>
          {view.subscriptions.length === 0 ? <p className="muted">Nie wykryto płatności powtarzających się co miesiąc (potrzeba co najmniej 3 miesięcy danych).</p> :
            <table className="mini">
              <thead><tr><th>Co</th><th>Miesięcznie</th><th>Rocznie</th></tr></thead>
              <tbody>{view.subscriptions.map(x => <tr key={x.name}><td>{x.name}<small> · od {x.months} mies.</small></td><td>{money2(x.monthlyAmount)}</td><td>{money(x.yearlyAmount)}</td></tr>)}</tbody>
              <tfoot><tr><td>Razem</td><td>{money2(view.subscriptions.reduce((a, x) => a + x.monthlyAmount, 0))}</td><td>{money(view.subscriptions.reduce((a, x) => a + x.yearlyAmount, 0))}</td></tr></tfoot>
            </table>}
        </section>
        <Simulator averages={view.averages} />
      </div>
    </>
  )
}

export function Tile({ label, value, note, tone }: { label: string; value: string; note?: string; tone?: 'good' | 'bad' }) {
  return <div className="tile"><span className="label">{label}</span><b className={tone}>{value}</b>{note && <small className={tone}>{note}</small>}</div>
}

function Simulator({ averages }: { averages: MonthView['averages'] }) {
  const options = averages.filter(a => !a.essential)
  const [category, setCategory] = useState(options[0]?.categoryId ?? '')
  const [pct, setPct] = useState(30)
  const [yearly, setYearly] = useState<number | null>(null)
  useEffect(() => { if (category) api.savings(category, pct).then(r => setYearly(r.yearly)) }, [category, pct])
  const avg = options.find(o => o.categoryId === category)
  if (options.length === 0) return null
  return (
    <section className="card">
      <h2>🧮 A gdyby tak ograniczyć…</h2>
      <label>Kategoria
        <select value={category} onChange={e => setCategory(e.target.value)}>
          {options.map(o => <option key={o.categoryId} value={o.categoryId}>{o.icon} {o.name} – średnio {money(o.monthlyAverage)}/mies.</option>)}
        </select>
      </label>
      <label>O ile procent: <b>{pct}%</b>
        <input type="range" min={10} max={100} step={10} value={pct} onChange={e => setPct(Number(e.target.value))} />
      </label>
      {yearly !== null && avg && <p className="big">
        Zostaje Ci <b className="good">{money(yearly)}</b> rocznie<br />
        <small className="muted">czyli {money(yearly / 12)} miesięcznie – zamiast {money(avg.monthlyAverage)} wydajesz {money(avg.monthlyAverage - yearly / 12)}.</small>
      </p>}
    </section>
  )
}
