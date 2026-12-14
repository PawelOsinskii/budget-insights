import { useEffect, useRef, useState, type ReactNode } from 'react'
import { money, money2 } from './format'

/** Szerokość kontenera (wykresy rysowane w pikselach, bez rozciągania tekstu). */
function useWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null)
  const [width, setWidth] = useState(600)
  useEffect(() => {
    if (!ref.current) return
    const ro = new ResizeObserver(([e]) => setWidth(Math.max(260, e.contentRect.width)))
    ro.observe(ref.current)
    return () => ro.disconnect()
  }, [])
  return [ref, width] as const
}

/** „Ładne” wartości osi: 0, 500, 1000… */
function ticks(min: number, max: number, count = 4) {
  const span = Math.max(1, max - min)
  const raw = span / count
  const pow = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map(s => s * pow).find(s => s >= raw) ?? raw
  const out: number[] = []
  for (let v = Math.floor(min / step) * step; ; v += step) { out.push(Math.round(v)); if (v >= max) break }
  return out
}

const short = (v: number) => Math.abs(v) >= 1000 ? `${(v / 1000).toLocaleString('pl-PL', { maximumFractionDigits: 1 })} tys.` : `${Math.round(v)}`

type Tip = { x: number; y: number; content: ReactNode } | null

function Tooltip({ tip }: { tip: Tip }) {
  if (!tip) return null
  return <div className="tooltip" style={{ left: tip.x, top: tip.y }} role="status">{tip.content}</div>
}

const H = 200, PAD = { l: 52, r: 12, t: 12, b: 26 }

/** Słupki w czasie (jedna seria) z najechaniem: wydatki dzień po dniu. */
export function DailyBars({ data, label }: { data: { key: string; label: string; value: number; tip: string }[]; label: string }) {
  const [ref, width] = useWidth<HTMLDivElement>()
  const [tip, setTip] = useState<Tip>(null)
  const [hover, setHover] = useState<number | null>(null)
  const max = Math.max(1, ...data.map(d => d.value))
  const axis = ticks(0, max)
  const top = axis[axis.length - 1]
  const plotW = width - PAD.l - PAD.r, plotH = H - PAD.t - PAD.b
  const band = plotW / data.length
  const barW = Math.max(2, Math.min(18, band - 2))
  const y = (v: number) => PAD.t + plotH - (v / top) * plotH
  return (
    <div className="chart" ref={ref} onMouseLeave={() => { setTip(null); setHover(null) }}>
      <svg width={width} height={H} role="img" aria-label={label}>
        {axis.map(v => <g key={v}>
          <line x1={PAD.l} x2={width - PAD.r} y1={y(v)} y2={y(v)} className="grid" />
          <text x={PAD.l - 6} y={y(v) + 4} textAnchor="end" className="axis">{short(v)}</text>
        </g>)}
        {data.map((d, i) => {
          const x = PAD.l + i * band + (band - barW) / 2
          const h = Math.max(0, y(0) - y(d.value))
          return <g key={d.key}>
            {d.value > 0 && <path className={`bar s1${hover !== null && hover !== i ? ' dim' : ''}`}
              d={`M${x},${y(0)} v${-Math.max(0, h - 2)} a2,2 0 0 1 2,-2 h${barW - 4} a2,2 0 0 1 2,2 v${Math.max(0, h - 2)} z`} />}
            <rect x={PAD.l + i * band} y={PAD.t} width={band} height={plotH} fill="transparent"
              onMouseMove={e => { setHover(i); setTip({ x: e.nativeEvent.offsetX, y: e.nativeEvent.offsetY, content: <><b>{d.label}</b><br />{d.tip}</> }) }} />
            {(i === 0 || (i + 1) % 5 === 0) && <text x={PAD.l + i * band + band / 2} y={H - 8} textAnchor="middle" className="axis">{d.label.split(' ')[0]}</text>}
          </g>
        })}
        <line x1={PAD.l} x2={width - PAD.r} y1={y(0)} y2={y(0)} className="baseline" />
      </svg>
      <Tooltip tip={tip} />
    </div>
  )
}

/** Linia (jedna seria) z celownikiem: bilans narastająco w miesiącu. */
export function BalanceLine({ data, label }: { data: { key: string; label: string; value: number }[]; label: string }) {
  const [ref, width] = useWidth<HTMLDivElement>()
  const [hover, setHover] = useState<number | null>(null)
  const values = data.map(d => d.value)
  const axis = ticks(Math.min(0, ...values), Math.max(0, ...values))
  const lo = axis[0], hi = axis[axis.length - 1]
  const plotW = width - PAD.l - PAD.r, plotH = H - PAD.t - PAD.b
  const x = (i: number) => PAD.l + (data.length <= 1 ? plotW / 2 : (i / (data.length - 1)) * plotW)
  const y = (v: number) => PAD.t + plotH - ((v - lo) / Math.max(1, hi - lo)) * plotH
  const path = data.map((d, i) => `${i ? 'L' : 'M'}${x(i).toFixed(1)},${y(d.value).toFixed(1)}`).join(' ')
  const h = hover !== null ? data[hover] : null
  return (
    <div className="chart" ref={ref} onMouseLeave={() => setHover(null)}
      onMouseMove={e => {
        const rel = (e.nativeEvent.offsetX - PAD.l) / plotW
        setHover(Math.max(0, Math.min(data.length - 1, Math.round(rel * (data.length - 1)))))
      }}>
      <svg width={width} height={H} role="img" aria-label={label}>
        {axis.map(v => <g key={v}>
          <line x1={PAD.l} x2={width - PAD.r} y1={y(v)} y2={y(v)} className={v === 0 ? 'baseline' : 'grid'} />
          <text x={PAD.l - 6} y={y(v) + 4} textAnchor="end" className="axis">{short(v)}</text>
        </g>)}
        <path d={path} className="line s1" />
        {data.map((d, i) => (i === 0 || (i + 1) % 5 === 0) &&
          <text key={d.key} x={x(i)} y={H - 8} textAnchor="middle" className="axis">{d.label.split(' ')[0]}</text>)}
        {h && hover !== null && <>
          <line x1={x(hover)} x2={x(hover)} y1={PAD.t} y2={PAD.t + plotH} className="crosshair" />
          <circle cx={x(hover)} cy={y(h.value)} r={5} className="dot s1" />
        </>}
      </svg>
      {h && hover !== null && <div className="tooltip" style={{ left: x(hover), top: y(h.value) }}><b>{h.label}</b><br />Bilans: {money2(h.value)}</div>}
    </div>
  )
}

/** Wpływy i wydatki w kolejnych miesiącach: słupki grupowane, dwie serie, legenda. */
export function TrendBars({ data, active, onPick }: {
  data: { key: string; label: string; income: number; expenses: number }[]; active?: string; onPick?: (key: string) => void
}) {
  const [ref, width] = useWidth<HTMLDivElement>()
  const [tip, setTip] = useState<Tip>(null)
  const max = Math.max(1, ...data.flatMap(d => [d.income, d.expenses]))
  const axis = ticks(0, max)
  const top = axis[axis.length - 1]
  const plotW = width - PAD.l - PAD.r, plotH = H - PAD.t - PAD.b
  const band = plotW / Math.max(1, data.length)
  const barW = Math.max(4, Math.min(22, band / 2 - 6))
  const y = (v: number) => PAD.t + plotH - (v / top) * plotH
  const bar = (x: number, v: number) => {
    const h = Math.max(0, y(0) - y(v))
    return `M${x},${y(0)} v${-Math.max(0, h - 4)} a4,4 0 0 1 4,-4 h${barW - 8} a4,4 0 0 1 4,4 v${Math.max(0, h - 4)} z`
  }
  return (
    <div className="chart" ref={ref} onMouseLeave={() => setTip(null)}>
      <div className="legend"><span><i className="sw s1" />Wpływy</span><span><i className="sw s2" />Wydatki</span></div>
      <svg width={width} height={H} role="img" aria-label="Wpływy i wydatki w kolejnych miesiącach">
        {axis.map(v => <g key={v}>
          <line x1={PAD.l} x2={width - PAD.r} y1={y(v)} y2={y(v)} className="grid" />
          <text x={PAD.l - 6} y={y(v) + 4} textAnchor="end" className="axis">{short(v)}</text>
        </g>)}
        {data.map((d, i) => {
          const cx = PAD.l + i * band + band / 2
          return <g key={d.key} className={active && active !== d.key ? 'dim' : ''}>
            {d.income > 0 && <path className="bar s1" d={bar(cx - barW - 1, d.income)} />}
            {d.expenses > 0 && <path className="bar s2" d={bar(cx + 1, d.expenses)} />}
            <rect x={PAD.l + i * band} y={PAD.t} width={band} height={plotH} fill="transparent" style={{ cursor: onPick ? 'pointer' : undefined }}
              onClick={() => onPick?.(d.key)}
              onMouseMove={e => setTip({ x: e.nativeEvent.offsetX, y: e.nativeEvent.offsetY, content: <>
                <b>{d.label}</b><br />Wpływy: {money(d.income)}<br />Wydatki: {money(d.expenses)}<br />Bilans: {money(d.income - d.expenses)}</> })} />
            <text x={cx} y={H - 8} textAnchor="middle" className={`axis${active === d.key ? ' strong' : ''}`}>{d.label}</text>
          </g>
        })}
        <line x1={PAD.l} x2={width - PAD.r} y1={y(0)} y2={y(0)} className="baseline" />
      </svg>
      <Tooltip tip={tip} />
    </div>
  )
}

/** Prognoza oszczędności narastająco: „tak jak teraz” i „z planem”, cel jako linia przerywana, zmiany rat jako kropki. */
export function SavingsLine({ data, goal, steps, label }: {
  data: { key: string; label: string; base: number; plan: number }[]
  goal: number | null
  steps: { key: string; text: string }[]
  label: string
}) {
  const [ref, width] = useWidth<HTMLDivElement>()
  const [hover, setHover] = useState<number | null>(null)
  const twoLines = data.some(d => d.plan !== d.base)
  const values = data.flatMap(d => [d.base, d.plan])
  const axis = ticks(Math.min(0, ...values), Math.max(0, ...values, goal ?? 0))
  const lo = axis[0], hi = axis[axis.length - 1]
  const plotW = width - PAD.l - PAD.r, plotH = H - PAD.t - PAD.b
  const x = (i: number) => PAD.l + (data.length <= 1 ? plotW / 2 : (i / (data.length - 1)) * plotW)
  const y = (v: number) => PAD.t + plotH - ((v - lo) / Math.max(1, hi - lo)) * plotH
  const path = (f: (d: typeof data[number]) => number) => data.map((d, i) => `${i ? 'L' : 'M'}${x(i).toFixed(1)},${y(f(d)).toFixed(1)}`).join(' ')
  const every = Math.max(1, Math.ceil(data.length / Math.max(2, Math.floor(plotW / 60))))
  const stepAt = new Map(steps.map(s => [data.findIndex(d => d.key === s.key), s.text]))
  const h = hover !== null ? data[hover] : null
  return (
    <div className="chart" ref={ref} onMouseLeave={() => setHover(null)}
      onMouseMove={e => {
        const rel = (e.nativeEvent.offsetX - PAD.l) / plotW
        setHover(Math.max(0, Math.min(data.length - 1, Math.round(rel * (data.length - 1)))))
      }}>
      <div className="legend">
        <span><i className="sw s1" />Tak jak teraz</span>
        {twoLines && <span><i className="sw s2" />Z planem oszczędzania</span>}
        {goal !== null && <span><i className="sw goal" />Cel</span>}
      </div>
      <svg width={width} height={H} role="img" aria-label={label}>
        {axis.map(v => <g key={v}>
          <line x1={PAD.l} x2={width - PAD.r} y1={y(v)} y2={y(v)} className={v === 0 ? 'baseline' : 'grid'} />
          <text x={PAD.l - 6} y={y(v) + 4} textAnchor="end" className="axis">{short(v)}</text>
        </g>)}
        {goal !== null && <line x1={PAD.l} x2={width - PAD.r} y1={y(goal)} y2={y(goal)} className="goal-line" />}
        {twoLines && <path d={path(d => d.plan)} className="line s2" />}
        <path d={path(d => d.base)} className="line s1" />
        {[...stepAt.keys()].filter(i => i >= 0).map(i => <circle key={i} cx={x(i)} cy={y(data[i].base)} r={4.5} className="dot s1" />)}
        {data.map((d, i) => i % every === 0 &&
          <text key={d.key} x={x(i)} y={H - 8} textAnchor="middle" className="axis">{d.label}</text>)}
        {h && hover !== null && <>
          <line x1={x(hover)} x2={x(hover)} y1={PAD.t} y2={PAD.t + plotH} className="crosshair" />
          {twoLines && <circle cx={x(hover)} cy={y(h.plan)} r={5} className="dot s2" />}
          <circle cx={x(hover)} cy={y(h.base)} r={5} className="dot s1" />
        </>}
      </svg>
      {h && hover !== null && <div className="tooltip" style={{ left: x(hover), top: y(h.base) }}>
        <b>{h.label}</b><br />Tak jak teraz: {money(h.base)}
        {twoLines && <><br />Z planem: {money(h.plan)}</>}
        {stepAt.get(hover) && <><br /><small>{stepAt.get(hover)}</small></>}
      </div>}
    </div>
  )
}
