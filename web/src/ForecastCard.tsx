import { useEffect, useState } from 'react'
import { api } from './api'
import { SavingsLine } from './charts'
import { day, money, monthName, signed } from './format'
import type { Forecast } from './types'

const ym = (iso: string) => { const [y, m] = iso.split('-').map(Number); return [y, m] as const }
const nameOf = (iso: string) => monthName(...ym(iso))
/** „od lutego 2027” – miesiąc w dopełniaczu. */
const fromMonth = (iso: string) => { const [y, m] = ym(iso); return new Date(y, m - 1, 1).toLocaleDateString('pl-PL', { day: 'numeric', month: 'long' }).replace(/^\d+\s*/, '') + ' ' + y }
const toMonthInput = (iso: string | null) => iso ? iso.slice(0, 7) : ''
const fromMonthInput = (v: string) => v ? `${v}-01` : null
const shortLabel = (iso: string) => {
  const [y, m] = ym(iso)
  return new Date(y, m - 1, 1).toLocaleDateString('pl-PL', { month: 'short' }).replace('.', '') + ` ${String(y).slice(2)}`
}

/**
 * Prognoza oszczędności: tempo z ostatnich pełnych miesięcy (mediana, bez dużych jednorazowych wydatków),
 * końce rat i leasingów, ręcznie dopisane raty, plan oszczędzania i cel. Liczy serwer – tu tylko widok.
 */
export function ForecastCard({ planVersion }: { planVersion: number }) {
  const [f, setF] = useState<Forecast | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [goal, setGoal] = useState('')
  const [manual, setManual] = useState({ name: '', monthly: '', start: '', end: '' })

  const show = (x: Forecast) => { setF(x); setGoal(x.settings.goal ? String(x.settings.goal) : '') }
  useEffect(() => { api.forecast().then(show, e => setError(e.message)) }, [planVersion])
  if (error && !f) return <p className="error">{error}</p>
  if (!f) return null

  async function run(action: () => Promise<Forecast>) {
    setBusy(true); setError('')
    try { show(await action()) } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  const settings = (patch: Partial<Forecast['settings']>) => run(() => api.forecastSettings({ ...f!.settings, ...patch }))
  const saveGoal = () => {
    const v = goal.trim() === '' ? null : Number(goal.replace(/\s/g, '').replace(',', '.'))
    if (v === f.settings.goal) return
    if (v !== null && !(v > 0)) { setError('Cel musi być kwotą większą od zera.'); return }
    settings({ goal: v })
  }

  const r = f.result, p = r.pace
  const years = f.settings.years
  const detected = f.fixed.filter(x => !x.manual), manualList = f.fixed.filter(x => x.manual)
  const yearEnds = r.points.filter((_, i) => (i + 1) % 12 === 0)

  return (
    <section className="card forecast">
      <h2>🔮 Prognoza oszczędności</h2>
      <p className="muted">Tempo to typowy (środkowy) bilans z ostatnich pełnych miesięcy – jeden drogi miesiąc go nie psuje, a duże jednorazowe wydatki
        są pominięte. Prognoza zakłada, że reszta zostaje jak teraz: bez inflacji, podwyżek i odsetek.</p>

      <div className="controls">
        <label>Tempo z ostatnich
          <select aria-label="Tempo z ostatnich" value={f.settings.windowMonths} disabled={busy} onChange={e => settings({ windowMonths: Number(e.target.value) })}>
            {[3, 6, 12].map(n => <option key={n} value={n}>{n} miesięcy</option>)}
          </select></label>
        <label>Prognoza na
          <select aria-label="Prognoza na" value={years} disabled={busy} onChange={e => settings({ years: Number(e.target.value) })}>
            {[1, 2, 3, 5].map(n => <option key={n} value={n}>{n} {n === 1 ? 'rok' : n < 5 ? 'lata' : 'lat'}</option>)}
          </select></label>
        <label>Cel (zł, opcjonalnie)
          <input aria-label="Cel" inputMode="decimal" value={goal} placeholder="np. 50000" disabled={busy}
            onChange={e => setGoal(e.target.value)} onBlur={saveGoal} onKeyDown={e => e.key === 'Enter' && saveGoal()} /></label>
      </div>
      {error && <p className="error">{error}</p>}

      <div className="result">
        <div>Typowo odkładacie
          <b className={p.monthly >= 0 ? 'good' : 'bad'}>{signed(p.monthly)} / mies.</b>
          <small className="muted">średnio {signed(p.average)} ({p.months.length} mies.), z roku {signed(p.average12)}</small>
        </div>
        <div>Za {years} {years === 1 ? 'rok' : years < 5 ? 'lata' : 'lat'} – tak jak teraz
          <b className={r.baseTotal >= 0 ? 'good' : 'bad'}>{money(r.baseTotal)}</b>
          {r.steps.length > 0 && <small className="muted">ze zmianami rat</small>}
        </div>
        {r.planMonthly > 0 && <div>Z planem oszczędzania
          <b className="good">{money(r.planTotal)}</b>
          <small className="muted">+{money(r.planMonthly)} / mies. z zaznaczonego planu</small>
        </div>}
        {r.goal !== null && <div>Cel {money(r.goal)}
          <b>{r.goalBase ? nameOf(r.goalBase) : 'nieosiągalny'}</b>
          <small className="muted">{r.goalBase ? (r.goalPlan && r.goalPlan !== r.goalBase ? `z planem: ${nameOf(r.goalPlan)}` : 'przy obecnym tempie')
            : r.goalPlan ? `z planem: ${nameOf(r.goalPlan)}` : 'przy obecnym tempie nie odkładacie'}</small>
        </div>}
      </div>

      {r.points.length > 0 && <SavingsLine label="Oszczędności narastająco – prognoza"
        data={r.points.map(x => ({ key: x.month, label: shortLabel(x.month), base: x.base, plan: x.withPlan }))}
        goal={r.goal} steps={r.steps.map(s => ({ key: s.month, text: `${signed(s.change)} / mies. – ${s.name}` }))} />}

      {r.steps.length > 0 && <>
        <h3>Zmiany tempa</h3>
        <ul className="rows">{r.steps.map(s => <li key={s.month + s.name}>
          <span>od <b>{fromMonth(s.month)}</b> – {s.change > 0 ? 'koniec' : 'początek'}: {s.name}</span>
          <b className={s.change > 0 ? 'good' : 'bad'}>{signed(s.change)} / mies.</b>
        </li>)}</ul>
      </>}

      <h3>Stałe płatności – do kiedy?</h3>
      <p className="muted small">Wpisz miesiąc ostatniej raty – od następnego ta kwota zostaje w kieszeni. Puste = płacisz dalej.</p>
      {detected.length === 0 ? <p className="muted">Nie znaleziono stałych płatności w ostatnich miesiącach.</p> :
        <ul className="rows">{detected.map(x => <li key={x.key}>
          <span><b>{x.name}</b> <small className="muted">· {money(x.monthly)} / mies.{x.lastPayment && ` · ostatnio ${day(x.lastPayment)}`}</small></span>
          <span className="end">ostatnia rata
            <input type="month" aria-label={`Ostatnia rata – ${x.name}`} value={toMonthInput(x.end)} disabled={busy}
              onChange={e => run(() => api.fixedEnd(x.key, fromMonthInput(e.target.value)))} /></span>
        </li>)}</ul>}

      <h3>Nowe raty (jeszcze ich nie ma w wyciągach)</h3>
      {manualList.length > 0 && <ul className="rows">{manualList.map(x => <li key={x.key}>
        <span><b>{x.name}</b> <small className="muted">· {money(x.monthly)} / mies. · od {x.start && fromMonth(x.start)}{x.end ? ` do ${fromMonth(x.end)}` : ' bez końca'}</small></span>
        <button className="danger" disabled={busy} onClick={() => run(() => api.removeFixed(x.key))}>Usuń</button>
      </li>)}</ul>}
      <form className="add" onSubmit={e => {
        e.preventDefault()
        run(() => api.addFixed({ name: manual.name, monthly: Number(manual.monthly.replace(',', '.')), start: fromMonthInput(manual.start), end: fromMonthInput(manual.end) }))
          .then(() => setManual({ name: '', monthly: '', start: '', end: '' }))
      }}>
        <label>Nazwa<input name="name" value={manual.name} onChange={e => setManual({ ...manual, name: e.target.value })} placeholder="np. rata za laptop" /></label>
        <label>Kwota / mies.<input inputMode="decimal" aria-label="Kwota miesięczna" value={manual.monthly} onChange={e => setManual({ ...manual, monthly: e.target.value })} /></label>
        <label>Od<input type="month" aria-label="Od" value={manual.start} onChange={e => setManual({ ...manual, start: e.target.value })} /></label>
        <label>Do<input type="month" aria-label="Do" value={manual.end} onChange={e => setManual({ ...manual, end: e.target.value })} /></label>
        <button disabled={busy || !manual.name.trim() || !manual.monthly}>+ Dodaj ratę</button>
      </form>

      {p.oneOffs.length > 0 && <>
        <h3>Jednorazowe wydatki – nie liczę ich do tempa</h3>
        <ul className="rows">{p.oneOffs.map(o => <li key={o.transactionId}>
          <label className="check"><input type="checkbox" checked={o.included} disabled={busy}
            onChange={() => run(() => api.forecastOneOff(o.transactionId, !o.included))} />
            <span>{o.name} <small className="muted">· {day(o.date)} {o.date.slice(0, 4)}</small></span></label>
          <b>{money(o.amount)}</b>
        </li>)}</ul>
        <p className="muted small">Zaznacz, jeśli taki wydatek będzie się powtarzał – wtedy liczy się do tempa.</p>
      </>}

      <details>
        <summary>Tabela: miesiące tempa i stan na koniec każdego roku</summary>
        <table><thead><tr><th>Miesiąc</th><th>Bilans</th><th>Do tempa</th></tr></thead>
          <tbody>{p.months.map(m => <tr key={`${m.year}-${m.month}`}><td>{monthName(m.year, m.month)}</td><td>{signed(m.balance)}</td><td>{signed(m.adjusted)}</td></tr>)}</tbody></table>
        <table><thead><tr><th>Koniec</th><th>Tak jak teraz</th><th>Z planem</th></tr></thead>
          <tbody>{yearEnds.map(x => <tr key={x.month}><td>{nameOf(x.month)}</td><td>{money(x.base)}</td><td>{money(x.withPlan)}</td></tr>)}</tbody></table>
      </details>
    </section>
  )
}
