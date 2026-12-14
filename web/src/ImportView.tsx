import { useEffect, useState } from 'react'
import { api } from './api'
import type { Account, Category, CsvMapping, CsvPreview, Household, Rule } from './types'

const day = (d: string) => new Date(d).toLocaleDateString('pl-PL')

export function ImportView({ household, onDone }: { household: Household; onDone: () => void }) {
  const family = household.mode === 'Family'
  const [accounts, setAccounts] = useState<Account[]>([])
  const [account, setAccount] = useState('')
  const [personId, setPersonId] = useState('')
  const known = accounts.find(a => a.account === account.trim())
  // Znane konto ma już właściciela – podpowiadamy go
  useEffect(() => { if (known?.personId) setPersonId(known.personId) }, [known?.personId])
  const [files, setFiles] = useState<File[]>([])
  const [busy, setBusy] = useState(false)
  const [log, setLog] = useState<string[]>([])
  const [mapping, setMapping] = useState<{ file: File; preview: CsvPreview; map: CsvMapping } | null>(null)
  const loadAccounts = () => api.accounts().then(setAccounts)
  useEffect(() => { loadAccounts() }, [])

  async function upload(list: File[], map?: CsvMapping) {
    setBusy(true)
    const out: string[] = []
    try {
      for (const f of list) {
        try {
          const r = await api.import(f, account.trim(), family ? personId : null, map)
          if (r.needsMapping) {
            setMapping({ file: f, preview: r.needsMapping, map: { date: 0, description: 1, amount: 2, headerRow: 0 } })
            out.push(`❓ ${f.name}: nie rozpoznano kolumn – wskaż je poniżej.`)
            continue
          }
          out.push(`✅ ${f.name}: dodano ${r.added} operacji${r.duplicates ? `, pominięto ${r.duplicates} już wczytanych` : ''}${r.transfers ? `, przelewy własne: ${r.transfers}` : ''}.`)
          if (r.tooOld) out.push(`📅 ${f.name}: pominięto ${r.tooOld} operacji starszych niż ${day(r.cutoff!)} (zakres ${household.yearsLimit} ${household.yearsLimit === 1 ? 'rok' : household.yearsLimit === 5 ? 'lat' : 'lata'} – zmienisz go w Ustawieniach).`)
          r.errors.slice(0, 5).forEach(e => out.push(`⚠️ ${e}`))
          if (r.errors.length > 5) out.push(`⚠️ …i ${r.errors.length - 5} innych wierszy`)
        } catch (e) { out.push(`❌ ${f.name}: ${(e as Error).message}`) }
      }
    } finally { setBusy(false) }
    setLog(out)
    setFiles([])
    loadAccounts()
    onDone()
  }

  return (
    <>
      <section className="card">
        <h2>📥 Wgraj wyciągi</h2>
        <p className="muted">PDF (wyciąg miesięczny) albo CSV (historia operacji z bankowości) – z dowolnego banku: PKO BP, Pekao, mBank,
          Millennium, Erste, Revolut i innych. Pliki zostają na tym komputerze, nic nie jest wysyłane do internetu.</p>
        <label>Konto
          <input list="accounts" placeholder="np. mBank – osobiste" value={account} onChange={e => setAccount(e.target.value)} maxLength={60} />
          <datalist id="accounts">{accounts.map(a => <option key={a.account} value={a.account} />)}</datalist>
        </label>
        {family && <label>Czyje to konto
          <select value={personId} disabled={!!known?.personId} onChange={e => setPersonId(e.target.value)}>
            <option value="">– wybierz osobę –</option>
            {household.people.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
        </label>}
        <label className="drop">
          <input type="file" multiple accept=".pdf,.csv,.txt" disabled={busy} onChange={e => setFiles(Array.from(e.target.files ?? []))} />
          {files.length ? files.map(f => f.name).join(', ') : 'Wybierz pliki PDF / CSV (można kilka naraz)'}
        </label>
        <button className="primary" disabled={busy || !files.length || !account.trim() || (family && !personId)} onClick={() => upload(files)}>{busy ? 'Wczytywanie…' : 'Wczytaj'}</button>
        {log.length > 0 && <ul className="log">{log.map((l, i) => <li key={i}>{l}</li>)}</ul>}
      </section>

      {mapping && <MappingCard state={mapping} setState={setMapping} onSave={m => { const f = mapping.file; setMapping(null); upload([f], m) }} />}

      <section className="card">
        <h2>🏦 Wczytane konta</h2>
        {accounts.length === 0 ? <EmptyDemo onDone={() => { loadAccounts(); onDone() }} /> :
          <ul className="accounts">{accounts.map(a => <li key={a.account}>
            <span><b>{a.account}</b>{a.personName && <em className="who">{a.personName}</em>}<small>{a.count} operacji · {day(a.from)} – {day(a.to)}</small></span>
            <button className="link danger" onClick={async () => {
              if (!confirm(`Usunąć wszystkie operacje z konta „${a.account}”?`)) return
              await api.deleteAccount(a.account); loadAccounts(); onDone()
            }}>Usuń</button>
          </li>)}</ul>}
      </section>
    </>
  )
}

function MappingCard({ state, setState, onSave }: {
  state: { file: File; preview: CsvPreview; map: CsvMapping }; setState: (s: typeof state) => void; onSave: (m: CsvMapping) => void
}) {
  const { preview, map } = state
  const cols = preview.header.map((h, i) => ({ i, name: h || `Kolumna ${i + 1}` }))
  const pick = (key: keyof CsvMapping, optional = false) => (
    <select value={map[key] ?? ''} onChange={e => setState({ ...state, map: { ...map, [key]: e.target.value === '' ? null : Number(e.target.value) } })}>
      {optional && <option value="">— brak —</option>}
      {cols.map(c => <option key={c.i} value={c.i}>{c.name}</option>)}
    </select>
  )
  return (
    <section className="card">
      <h2>Wskaż kolumny w „{state.file.name}”</h2>
      <div className="mapping">
        <label>Data {pick('date')}</label>
        <label>Opis {pick('description')}</label>
        <label>Kwota {pick('amount')}</label>
        <label>Kontrahent {pick('counterparty', true)}</label>
      </div>
      <div className="scroll"><table className="mini">
        <thead><tr>{cols.map(c => <th key={c.i}>{c.name}</th>)}</tr></thead>
        <tbody>{preview.rows.slice(0, 5).map((r, i) => <tr key={i}>{r.map((v, j) => <td key={j}>{v}</td>)}</tr>)}</tbody>
      </table></div>
      <button className="primary" onClick={() => onSave(map)}>Wczytaj z tymi kolumnami</button>
    </section>
  )
}

function EmptyDemo({ onDone }: { onDone: () => void }) {
  return <div>
    <p className="muted">Jeszcze nic nie wczytano. Chcesz najpierw zobaczyć, jak to działa?</p>
    <button onClick={async () => { await api.demo(); onDone() }}>✨ Wczytaj przykładowe dane (fikcyjna osoba)</button>
    <p className="muted small">Przykładowe pliki: <a href="/api/samples/pko.pdf">pko-przyklad.pdf</a> · <a href="/api/samples/mbank.csv">mbank-przyklad.csv</a> · <a href="/api/samples/revolut.csv">revolut-przyklad.csv</a></p>
  </div>
}

export function Rules({ categories }: { categories: Category[] }) {
  const [rules, setRules] = useState<Rule[]>([])
  const [phrase, setPhrase] = useState('')
  const [categoryId, setCategoryId] = useState('restaurants')
  const [error, setError] = useState('')
  const load = () => api.rules().then(setRules)
  useEffect(() => { load() }, [])
  const cat = (id: string) => categories.find(c => c.id === id)
  return (
    <section className="card">
      <h2>🏷️ Twoje reguły kategorii</h2>
      <p className="muted">Gdy opis albo kontrahent operacji zawiera frazę, operacja trafia do wybranej kategorii. Twoje reguły mają pierwszeństwo przed wbudowanymi
        (Biedronka, Żabka, Uber, Netflix…). Najwygodniej dodawać je, zmieniając kategorię na liście operacji.</p>
      <form className="row" onSubmit={async e => {
        e.preventDefault(); setError('')
        try { await api.addRule(phrase, categoryId); setPhrase(''); load() } catch (err) { setError((err as Error).message) }
      }}>
        <input placeholder="Fraza, np. hala sportowa" value={phrase} onChange={e => setPhrase(e.target.value)} />
        <select value={categoryId} onChange={e => setCategoryId(e.target.value)}>{categories.map(c => <option key={c.id} value={c.id}>{c.icon} {c.name}</option>)}</select>
        <button className="primary">Dodaj</button>
      </form>
      {error && <p className="error">{error}</p>}
      {rules.length === 0 ? <p className="muted">Brak własnych reguł.</p> :
        <ul className="accounts">{rules.map(r => <li key={r.id}>
          <span>„{r.phrase}”{r.amount != null && <> na {r.amount.toLocaleString("pl-PL", { minimumFractionDigits: 2 })} zł</>} → {cat(r.categoryId)?.icon} {cat(r.categoryId)?.name}</span>
          <button className="link danger" onClick={async () => { await api.deleteRule(r.id); load() }}>Usuń</button>
        </li>)}</ul>}
    </section>
  )
}
