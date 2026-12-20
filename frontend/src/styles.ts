/** Shared class names and score colours. Kept out of ui.tsx so that file only exports components. */

/* ---------- Buttons (class names, so <a> and <button> share them) ---------- */

const base =
  'inline-flex items-center justify-center gap-2 rounded-full font-semibold transition-colors cursor-pointer disabled:cursor-not-allowed disabled:opacity-50'
export const btn = {
  primary: `${base} h-11 px-6 text-[15px] bg-brand text-white hover:bg-brand-hover`,
  secondary: `${base} h-11 px-6 text-[15px] border border-slate-300 bg-white text-ink hover:bg-canvas`,
  small: `${base} h-9 px-4 text-sm border border-slate-300 bg-white text-ink hover:bg-canvas`,
  ghost: `${base} h-9 px-3 text-sm text-subtle hover:bg-line-soft hover:text-ink`,
  danger: `${base} h-9 px-3 text-sm text-weak hover:bg-weak-bg`,
}

export type Tone = 'good' | 'okay' | 'weak'
export function toneOf(score: number): Tone {
  if (score >= 7) return 'good'
  return score >= 4 ? 'okay' : 'weak'
}
export const toneClasses: Record<Tone, { text: string; bg: string; line: string; stroke: string }> = {
  good: { text: 'text-good', bg: 'bg-good-bg', line: 'border-good-line', stroke: '#10B981' },
  okay: { text: 'text-okay', bg: 'bg-okay-bg', line: 'border-okay-line', stroke: '#F59E0B' },
  weak: { text: 'text-weak', bg: 'bg-weak-bg', line: 'border-weak-line', stroke: '#EF4444' },
}


/* ---------- Forms ---------- */

export const minPasswordLength = 8

export const field =
  'h-11 w-full rounded-[10px] border border-slate-300 bg-white px-3.5 text-[15px] text-ink placeholder:text-slate-400 focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none'

/* ---------- Jobs ---------- */

export const sponsorshipLabels = {
  ok: { label: 'Sponsorship available', className: 'border-good-line bg-good-bg text-good' },
  blocked: { label: 'No sponsorship', className: 'border-weak-line bg-weak-bg text-weak' },
  unknown: { label: 'Sponsorship not mentioned', className: 'border-line bg-canvas text-muted' },
} as const

/** Fit scores are 0–100; reuse the 0–10 score colours. */
export function fitTone(fitScore: number) {
  return toneClasses[toneOf(fitScore / 10)]
}
