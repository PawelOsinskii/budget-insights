import { useState } from 'react'
import { api } from './api'
import type { Household, Mode } from './types'

const YEARS = [1, 2, 3, 5]

/** Pierwsze uruchomienie i ustawienia: budżet jednej osoby albo rodziny, osoby i zakres lat. */
export function Setup({ household, onSaved }: { household: Household; onSaved: () => void }) {
  const [mode, setMode] = useState<Mode>(household.configured ? household.mode : 'Family')
  const [people, setPeople] = useState<{ id?: string; name: string }[]>(
    household.people.length ? household.people : [{ name: '' }, { name: '' }])
  const [years, setYears] = useState(household.yearsLimit)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const list = mode === 'Single' ? people.slice(0, 1) : people
  const setName = (i: number, name: string) => setPeople(p => p.map((x, j) => j === i ? { ...x, name } : x))

  async function save() {
    const chosen = mode === 'Single' ? list.filter(p => p.name.trim()) : list
    if (household.configured && years < household.yearsLimit &&
      !confirm(`Krótszy zakres usunie operacje starsze niż ${years} ${years === 1 ? 'rok' : 'lata'}. Kontynuować?`)) return
    setBusy(true); setError('')
    try {
      const r = await api.saveHousehold(mode, years, chosen.map(p => ({ id: p.id, name: p.name.trim() })))
      if (r.removedOld) alert(`Usunięto ${r.removedOld} operacji spoza nowego zakresu.`)
      onSaved()
    } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }

  return (
    <section className="card setup">
      <h2>{household.configured ? '⚙️ Ustawienia budżetu' : '👋 Zacznijmy – czyj to budżet?'}</h2>
      <div className="choice" role="radiogroup" aria-label="Rodzaj budżetu">
        <button role="radio" aria-checked={mode === 'Single'} className={mode === 'Single' ? 'active' : ''} onClick={() => setMode('Single')}>
          <span>🙋</span><b>Jedna osoba</b><small>Twoje konta</small>
        </button>
        <button role="radio" aria-checked={mode === 'Family'} className={mode === 'Family' ? 'active' : ''} onClick={() => setMode('Family')}>
          <span>👨‍👩‍👧</span><b>Rodzina</b><small>Konta kilku osób, np. Twoje i małżonka – sumowane razem</small>
        </button>
      </div>

      {mode === 'Family' ? <>
        <h3>Osoby</h3>
        {list.map((p, i) => <div className="row" key={p.id ?? i}>
          <input aria-label={`Osoba ${i + 1}`} placeholder={i === 0 ? 'np. Paweł' : 'np. Ania'} value={p.name} maxLength={40} onChange={e => setName(i, e.target.value)} />
          {list.length > 2 && <button className="link danger" onClick={() => setPeople(x => x.filter((_, j) => j !== i))}>Usuń</button>}
        </div>)}
        {list.length < 8 && <button className="link" onClick={() => setPeople(x => [...x, { name: '' }])}>+ Dodaj osobę</button>}
        <p className="muted">Przelewy między kontami tych osób (np. na wspólne wydatki) nie liczą się jako wydatek ani wpływ.
          Wpisz imię i nazwisko (np. „Jan Kowalski”) – wtedy przelew do tej osoby z innego banku też będzie przelewem własnym.</p>
      </> : <label>Imię (opcjonalnie)
        <input placeholder="np. Paweł" value={list[0]?.name ?? ''} maxLength={40} onChange={e => setName(0, e.target.value)} />
      </label>}

      <label>Zakres historii
        <select value={years} onChange={e => setYears(Number(e.target.value))}>
          {YEARS.map(y => <option key={y} value={y}>{y} {y === 1 ? 'rok' : y === 5 ? 'lat' : 'lata'} wstecz</option>)}
        </select>
      </label>
      <p className="muted">Starsze operacje z wyciągów są pomijane (z informacją, ile ich było).</p>

      {error && <p className="error">{error}</p>}
      <button className="primary" disabled={busy} onClick={save}>{busy ? 'Zapisywanie…' : household.configured ? 'Zapisz' : 'Dalej – wgraj wyciągi'}</button>
    </section>
  )
}
