import { useEffect, useState } from 'react'
import { api } from './api'
import { money2 } from './format'
import type { Category, MerchantInfo, Suggestion } from './types'

const CONF: Record<Suggestion['confidence'], string> = { high: 'pewne', medium: 'raczej', low: 'niepewne' }

/**
 * „Rozpoznaj z Claude”: zaznaczasz nieznane firmy → kopiujesz prompt (same nazwy, bez kwot i dat) → wklejasz go w Claude →
 * wklejasz odpowiedź → podgląd z możliwością poprawek → zapis jako reguły.
 */
export function ClaudeCard({ categories, onApplied }: { categories: Category[]; onApplied: (msg: string) => void }) {
  const [merchants, setMerchants] = useState<MerchantInfo[] | null>(null)
  const [picked, setPicked] = useState<Set<string>>(new Set())
  const [prompt, setPrompt] = useState('')
  const [copied, setCopied] = useState(false)
  const [answer, setAnswer] = useState('')
  const [preview, setPreview] = useState<(Suggestion & { use: boolean })[] | null>(null)
  const [errors, setErrors] = useState<string[]>([])
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const allowed = categories.filter(c => !c.income && c.id !== 'transfer' && c.id !== 'cash')

  const load = () => api.unknownMerchants().then(list => { setMerchants(list); setPicked(new Set(list.map(m => m.phrase))) })
  useEffect(() => { load() }, [])
  if (!merchants || merchants.length === 0) return null

  const phrases = merchants.filter(m => picked.has(m.phrase)).map(m => m.phrase)
  const toggle = (p: string) => setPicked(s => { const n = new Set(s); if (n.has(p)) n.delete(p); else n.add(p); return n })

  async function step(f: () => Promise<void>) {
    setBusy(true); setError('')
    try { await f() } catch (e) { setError((e as Error).message) } finally { setBusy(false) }
  }
  const copy = () => step(async () => {
    const r = await api.claudePrompt(phrases)
    setPrompt(r.prompt); setPreview(null)
    try { await navigator.clipboard.writeText(r.prompt); setCopied(true) } catch { setCopied(false) }
  })
  const parse = () => step(async () => {
    const r = await api.claudeParse(phrases, answer)
    setPreview(r.suggestions.map(s => ({ ...s, use: s.categoryId === 'other' || s.confidence !== 'low' }))); setErrors(r.errors)
  })
  const apply = () => step(async () => {
    const items = preview!.filter(p => p.use).map(p => ({ phrase: p.phrase, categoryId: p.categoryId }))
    const r = await api.claudeApply(items)
    onApplied(`🤖 Zapisano ${r.rules} ${rules(r.rules)} z rozpoznania Claude.${r.skipped ? ` Bez kategorii (nie pytamy więcej): ${r.skipped}.` : ''}`)
    setPrompt(''); setAnswer(''); setPreview(null); setErrors([]); load()
  })

  return (
    <section className="card claude">
      <h2>🤖 Rozpoznaj nieznane firmy z Claude</h2>
      <p className="muted">Do Claude trafią <b>tylko nazwy</b> zaznaczonych firm – bez kwot, dat i numerów kont. Nic nie jest wysyłane samo:
        kopiujesz polecenie, wklejasz je w aplikacji Claude, a odpowiedź wklejasz tutaj. Odznacz imiona i nazwiska osób prywatnych.</p>
      <ol className="steps">
        <li>
          <b>Zaznacz firmy</b> ({phrases.length} z {merchants.length})
          <ul className="pick">{merchants.map(m => <li key={m.phrase}>
            <label className="check"><input type="checkbox" checked={picked.has(m.phrase)} onChange={() => toggle(m.phrase)} />
              <span>{m.name} <small className="muted">· {m.count}× · {money2(m.total)}</small></span></label>
          </li>)}</ul>
        </li>
        <li>
          <button className="primary" disabled={busy || phrases.length === 0} onClick={copy}>📋 Kopiuj polecenie dla Claude</button>{' '}
          <a href="https://claude.ai/new" target="_blank" rel="noreferrer">Otwórz Claude ↗</a>
          {prompt && <>{copied ? <p className="ok">Skopiowano – wklej w Claude.</p> : <p className="muted">Skopiuj ręcznie:</p>}
            <textarea aria-label="Polecenie dla Claude" readOnly rows={copied ? 3 : 8} value={prompt} onFocus={e => e.currentTarget.select()} /></>}
        </li>
        <li>
          <label>Wklej odpowiedź Claude
            <textarea aria-label="Odpowiedź Claude" rows={5} value={answer} onChange={e => setAnswer(e.target.value)} placeholder='[{"id": 1, "category": "restaurants", …}]' />
          </label>
          <button disabled={busy || !answer.trim() || phrases.length === 0} onClick={parse}>👀 Pokaż podgląd</button>
        </li>
      </ol>
      {error && <p className="error">{error}</p>}
      {errors.length > 0 && <ul className="log">{errors.map((e, i) => <li key={i}>⚠️ {e}</li>)}</ul>}
      {preview && (preview.length === 0 ? <p className="muted">Claude nie rozpoznał żadnej firmy – zostają w „Do wyjaśnienia”.</p> : <>
        <ul className="preview">{preview.map((p, i) => <li key={p.phrase} className={p.use ? '' : 'off'}>
          <label className="check"><input type="checkbox" checked={p.use} onChange={() => setPreview(preview.map((x, j) => j === i ? { ...x, use: !x.use } : x))} />
            <span><b>{p.name}</b>{p.note && <small className="muted"> – {p.note}</small>}<br />
              <small className={`conf ${p.confidence}`}>{CONF[p.confidence]}</small><small className="muted"> · {p.count}× · {money2(p.total)}</small></span></label>
          <select aria-label={`Kategoria – ${p.name}`} value={p.categoryId} onChange={e => setPreview(preview.map((x, j) => j === i ? { ...x, categoryId: e.target.value } : x))}>
            {allowed.map(c => <option key={c.id} value={c.id}>{c.icon} {c.id === 'other' ? 'Inne – nie pytaj więcej' : c.name}</option>)}
          </select>
        </li>)}</ul>
        <button className="primary" disabled={busy || !preview.some(p => p.use)} onClick={apply}>✅ Zapisz jako reguły ({preview.filter(p => p.use).length})</button>
      </>)}
    </section>
  )
}

/** 1 regułę, 2–4 reguły, 5+ reguł (12–14 – reguł). */
const rules = (n: number) => n === 1 ? 'regułę' : n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14) ? 'reguły' : 'reguł'
