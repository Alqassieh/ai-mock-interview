import { useEffect, useRef, useState, type ReactNode } from 'react'

/* Shared chart pieces for the dashboard. Hand-built SVG: one series, brand blue,
   recessive grid, dashed reference line, hover tooltips, and a table view. */

const BRAND = '#2E5BFF'
const GRID = '#EEF2F6'
const AXIS_TEXT = '#64748B'
const REF = '#64748B'

function useWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null)
  const [width, setWidth] = useState(0)
  useEffect(() => {
    const el = ref.current
    if (!el) return
    const ro = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width)))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])
  return [ref, width] as const
}

function Tooltip({ x, y, children }: { x: number; y: number; children: ReactNode }) {
  return (
    <div
      role="presentation"
      className="pointer-events-none absolute z-10 min-w-36 -translate-x-1/2 -translate-y-[calc(100%+12px)] rounded-lg border border-line bg-white px-3 py-2 text-xs shadow-lg shadow-slate-900/10"
      style={{ left: x, top: y }}
    >
      {children}
    </div>
  )
}

/** Card with a Chart / Table switch, so no value is only reachable by hovering. */
export function ChartCard({
  title,
  subtitle,
  table,
  children,
}: {
  title: string
  subtitle: string
  table: ReactNode
  children: ReactNode
}) {
  const [asTable, setAsTable] = useState(false)
  return (
    <section className="flex flex-col rounded-2xl border border-line p-5 sm:p-6">
      <div className="mb-5 grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4">
        <h3 className="text-[15px] font-bold">{title}</h3>
        <div className="flex shrink-0 rounded-full border border-line p-0.5 text-xs font-semibold" role="group" aria-label={`${title} view`}>
          {(['Chart', 'Table'] as const).map((v) => {
            const on = (v === 'Table') === asTable
            return (
              <button
                key={v}
                type="button"
                aria-pressed={on}
                onClick={() => setAsTable(v === 'Table')}
                className={`cursor-pointer rounded-full px-2.5 py-1 ${on ? 'bg-ink text-white' : 'text-muted hover:text-ink'}`}
              >
                {v}
              </button>
            )
          })}
        </div>
        <p className="col-span-2 mt-1 text-[13px] text-muted">{subtitle}</p>
      </div>
      <div className="flex-1">{asTable ? table : children}</div>
    </section>
  )
}

export const tableClass = 'w-full text-left text-[13px] [&_td]:border-t [&_td]:border-line-soft [&_td]:py-2 [&_th]:pb-2 [&_th]:font-medium [&_th]:text-muted'

/* ---------- Score over time ---------- */

export type TrendPoint = { id: string; title: string; date: Date; score: number }

const shortDate = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric' })
const TARGET = 7

export function ScoreTrend({ points }: { points: TrendPoint[] }) {
  const [ref, width] = useWidth<HTMLDivElement>()
  const [hover, setHover] = useState<number | null>(null)
  const height = 220
  const m = { top: 14, right: 40, bottom: 28, left: 30 }
  const w = Math.max(0, width - m.left - m.right)
  const h = height - m.top - m.bottom

  const x = (i: number) => m.left + (points.length === 1 ? w / 2 : (i / (points.length - 1)) * w)
  const y = (s: number) => m.top + h - (s / 10) * h
  const line = points.map((p, i) => `${i ? 'L' : 'M'}${x(i)},${y(p.score)}`).join('')
  const area = points.length > 1 ? `${line}L${x(points.length - 1)},${y(0)}L${x(0)},${y(0)}Z` : ''
  const last = points[points.length - 1]

  // Show at most ~6 date labels so they never collide.
  const step = Math.max(1, Math.ceil(points.length / Math.max(1, Math.floor(w / 90))))

  function onMove(e: React.PointerEvent<SVGSVGElement>) {
    const rect = e.currentTarget.getBoundingClientRect()
    const px = e.clientX - rect.left
    let best = 0
    points.forEach((_, i) => {
      if (Math.abs(x(i) - px) < Math.abs(x(best) - px)) best = i
    })
    setHover(best)
  }

  const hp = hover !== null ? points[hover] : null

  return (
    <div ref={ref} className="relative">
      {width > 0 && (
        <svg
          width={width}
          height={height}
          role="img"
          aria-label={`Score over time, ${points.length} interviews, latest ${last.score} out of 10`}
          onPointerMove={onMove}
          onPointerLeave={() => setHover(null)}
          className="block touch-none"
        >
          {[0, 2.5, 5, 7.5, 10].map((t) => (
            <g key={t}>
              <line x1={m.left} x2={m.left + w} y1={y(t)} y2={y(t)} stroke={GRID} strokeWidth={1} />
              <text x={m.left - 8} y={y(t)} dy="0.32em" textAnchor="end" fontSize={11} fill={AXIS_TEXT}>
                {t}
              </text>
            </g>
          ))}
          {/* Reference line: what counts as a strong score */}
          <line x1={m.left} x2={m.left + w} y1={y(TARGET)} y2={y(TARGET)} stroke={REF} strokeWidth={1.5} strokeDasharray="6 4" />
          <text x={m.left + 6} y={y(TARGET) - 6} fontSize={11} fill={AXIS_TEXT}>
            Strong (7)
          </text>

          {area && <path d={area} fill={BRAND} fillOpacity={0.08} />}
          {points.length > 1 && <path d={line} fill="none" stroke={BRAND} strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />}

          {hp && hover !== null && (
            <line x1={x(hover)} x2={x(hover)} y1={m.top} y2={m.top + h} stroke="#CBD5E1" strokeWidth={1} />
          )}

          {points.map((p, i) => (
            <circle
              key={p.id}
              cx={x(i)}
              cy={y(p.score)}
              r={hover === i ? 6 : 4.5}
              fill={BRAND}
              stroke="#fff"
              strokeWidth={2}
            />
          ))}

          {/* End label: the latest score */}
          {points.length > 1 && hover === null && (
            <text x={x(points.length - 1) + 10} y={y(last.score)} dy="0.32em" fontSize={12} fontWeight={700} fill="#0F172A">
              {last.score}
            </text>
          )}

          {points.map((p, i) =>
            i % step === 0 || i === points.length - 1 ? (
              <text key={p.id} x={x(i)} y={height - 8} textAnchor="middle" fontSize={11} fill={AXIS_TEXT}>
                {shortDate.format(p.date)}
              </text>
            ) : null,
          )}
        </svg>
      )}
      {hp && hover !== null && (
        <Tooltip x={x(hover)} y={y(hp.score)}>
          <p className="text-sm font-bold text-ink">
            {hp.score}
            <span className="font-medium text-muted"> / 10</span>
          </p>
          <p className="mt-0.5 max-w-48 truncate font-medium text-ink">{hp.title}</p>
          <p className="text-muted">{shortDate.format(hp.date)}</p>
        </Tooltip>
      )}
    </div>
  )
}

/* ---------- Average by question type ---------- */

export type TypeAverage = { type: string; average: number; count: number }

export function TypeBars({ data }: { data: TypeAverage[] }) {
  const [hover, setHover] = useState<string | null>(null)
  const weakest = data.length > 1 ? data.reduce((a, b) => (b.average < a.average ? b : a)) : null
  return (
    <ul className="flex h-full flex-col justify-center gap-5 pb-2" aria-label="Average score by question type">
      {data.map((d) => (
        <li
          key={d.type}
          className="relative"
          onPointerEnter={() => setHover(d.type)}
          onPointerLeave={() => setHover(null)}
        >
          <div className="mb-1.5 flex items-baseline justify-between gap-2 text-[13px]">
            <span className="font-semibold text-ink capitalize">
              {d.type}
              {weakest?.type === d.type && (
                <span className="ml-2 rounded-full bg-line-soft px-2 py-0.5 text-[11px] font-semibold text-subtle normal-case">
                  Practice next
                </span>
              )}
            </span>
            <span className="font-bold text-ink tabular-nums">{d.average}</span>
          </div>
          <div className="h-5 w-full rounded-r-[4px] bg-canvas" aria-hidden="true">
            <div className="h-5 rounded-r-[4px] bg-brand" style={{ width: `${(d.average / 10) * 100}%` }} />
          </div>
          {hover === d.type && (
            <p className="mt-1.5 text-xs text-muted">
              Average of {d.count} {d.count === 1 ? 'question' : 'questions'}
            </p>
          )}
        </li>
      ))}
    </ul>
  )
}
