import { useEffect, useRef, useState, type ReactNode } from 'react'
import { toneClasses, toneOf } from './styles.ts'

/* ---------- Brand ---------- */

export function LogoMark({ size = 28, className = '' }: { size?: number; className?: string }) {
  // A speech bubble with a cursor: click into an interview conversation.
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true" className={`shrink-0 ${className}`}>
      <rect width="32" height="32" rx="9" fill="#2E5BFF" />
      <rect x="6.5" y="7" width="19" height="14.5" rx="4.5" fill="#fff" />
      <path d="M10 20v5l5-4z" fill="#fff" />
      <path
        d="M13.6 10.2v8.9l2.4-2.3 1.7 3.6 1.9-.9-1.7-3.5h3.3z"
        fill="#2E5BFF"
        stroke="#2E5BFF"
        strokeWidth="0.6"
        strokeLinejoin="round"
      />
    </svg>
  )
}

export function Logo({ size = 28, compact = false }: { size?: number; compact?: boolean }) {
  return (
    <span className="flex items-center gap-2.5">
      <LogoMark size={size} />
      <span className={`text-[16px] font-bold tracking-tight whitespace-nowrap text-ink ${compact ? 'hidden sm:inline' : ''}`}>
        Click<span className="text-brand">View</span>
      </span>
    </span>
  )
}

/* ---------- Feedback ---------- */

export function Alert({ children, onRetry }: { children: ReactNode; onRetry?: () => void }) {
  return (
    <div
      role="alert"
      className="flex items-start gap-3 rounded-xl border border-weak-line bg-weak-bg px-4 py-3 text-[14px] text-weak"
    >
      <Icon name="alert" className="mt-0.5 size-4 shrink-0" />
      <span className="flex-1">{children}</span>
      {onRetry && (
        <button type="button" onClick={onRetry} className="font-semibold underline underline-offset-2">
          Try again
        </button>
      )}
    </div>
  )
}

export function Spinner({ className = 'size-5' }: { className?: string }) {
  return (
    <span
      aria-hidden="true"
      className={`inline-block animate-spin rounded-full border-2 border-brand-line border-t-brand ${className}`}
    />
  )
}

export function Skeleton({ className = '' }: { className?: string }) {
  return <span aria-hidden="true" className={`block animate-pulse rounded-lg bg-line-soft ${className}`} />
}

export function EmptyState({ icon, title, action }: { icon: IconName; title: string; action?: ReactNode }) {
  return (
    <div className="flex flex-col items-center gap-4 rounded-2xl border border-dashed border-line px-6 py-14 text-center">
      <span className="flex size-12 items-center justify-center rounded-xl bg-brand-soft text-brand">
        <Icon name={icon} className="size-6" />
      </span>
      <p className="text-[15px] text-muted">{title}</p>
      {action}
    </div>
  )
}

/* ---------- Scores ---------- */

export function ScoreBadge({ score }: { score: number | null }) {
  if (score === null) {
    return <span className="inline-block min-w-11 rounded-full bg-line-soft px-2.5 py-1 text-center text-[13px] font-bold text-muted">–</span>
  }
  const t = toneClasses[toneOf(score)]
  return (
    <span className={`inline-block min-w-11 rounded-full px-2.5 py-1 text-center text-[13px] font-bold ${t.bg} ${t.text}`}>
      {score}
    </span>
  )
}

export function Ring({
  value,
  max,
  size,
  stroke,
  color,
  children,
  label,
}: {
  value: number
  max: number
  size: number
  stroke: number
  color: string
  children: ReactNode
  label: string
}) {
  const r = (size - stroke) / 2
  const c = 2 * Math.PI * r
  const offset = c * (1 - Math.max(0, Math.min(1, value / max)))
  return (
    <div className="relative shrink-0" style={{ width: size, height: size }} role="img" aria-label={label}>
      <svg width={size} height={size} aria-hidden="true">
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="#F1F5F9" strokeWidth={stroke} />
        <circle
          cx={size / 2}
          cy={size / 2}
          r={r}
          fill="none"
          stroke={color}
          strokeWidth={stroke}
          strokeLinecap="round"
          strokeDasharray={c}
          strokeDashoffset={offset}
          transform={`rotate(-90 ${size / 2} ${size / 2})`}
          style={{ transition: 'stroke-dashoffset 0.3s linear, stroke 0.3s' }}
        />
      </svg>
      <div className="absolute inset-0 flex flex-col items-center justify-center">{children}</div>
    </div>
  )
}

/** A company's initial in a tile, so job lists don't depend on outside logo services. */
export function CompanyMark({ name, size = 44 }: { name: string; size?: number }) {
  return (
    <span
      aria-hidden="true"
      className="flex shrink-0 items-center justify-center rounded-xl border border-line bg-canvas font-bold text-ink"
      style={{ width: size, height: size, fontSize: size * 0.4 }}
    >
      {name.trim()[0]?.toUpperCase() ?? '?'}
    </span>
  )
}

/* ---------- Avatar + account menu ---------- */

export type User = {
  id: string
  email: string
  name: string
  pictureUrl: string | null
  /** Optional until the backend sends them. */
  hasPassword?: boolean
  hasGoogle?: boolean
}

function initials(name: string) {
  const parts = name.trim().split(/\s+/)
  return ((parts[0]?.[0] ?? '') + (parts.length > 1 ? parts[parts.length - 1][0] : '')).toUpperCase() || '?'
}

export function Avatar({ user, size = 34 }: { user: User; size?: number }) {
  if (user.pictureUrl) {
    return (
      <img
        src={user.pictureUrl}
        alt=""
        referrerPolicy="no-referrer"
        className="shrink-0 rounded-full object-cover"
        style={{ width: size, height: size }}
      />
    )
  }
  return (
    <span
      aria-hidden="true"
      className="flex shrink-0 items-center justify-center rounded-full bg-brand-soft text-[13px] font-bold text-brand"
      style={{ width: size, height: size }}
    >
      {initials(user.name)}
    </span>
  )
}

export function AccountMenu({ user, onSignOut }: { user: User; onSignOut: () => void }) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    function onPointer(e: PointerEvent) {
      if (!ref.current?.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('pointerdown', onPointer)
    return () => document.removeEventListener('pointerdown', onPointer)
  }, [open])

  return (
    <div
      ref={ref}
      className="relative"
      onKeyDown={(e) => {
        if (e.key === 'Escape') setOpen(false)
      }}
    >
      <button
        type="button"
        aria-label="Account menu"
        aria-expanded={open}
        onClick={() => setOpen((o) => !o)}
        className="flex cursor-pointer items-center gap-1.5 rounded-full p-1 hover:bg-line-soft"
      >
        <Avatar user={user} />
        <Icon name="chevronDown" className="size-4 text-muted" />
      </button>
      {open && (
        <div className="absolute top-full right-0 z-20 mt-2 w-64 overflow-hidden rounded-xl border border-line bg-white shadow-lg shadow-slate-900/5">
          <div className="flex items-center gap-3 border-b border-line-soft px-4 py-3">
            <Avatar user={user} size={36} />
            <div className="min-w-0">
              <p className="truncate text-sm font-semibold">{user.name}</p>
              <p className="truncate text-[13px] text-muted">{user.email}</p>
            </div>
          </div>
          <a
            href="#/settings"
            onClick={() => setOpen(false)}
            className="flex w-full items-center gap-2.5 px-4 py-3 text-left text-sm text-subtle hover:bg-canvas hover:text-ink"
          >
            <Icon name="shield" className="size-4" />
            Account
          </a>
          <button
            type="button"
            onClick={onSignOut}
            className="flex w-full cursor-pointer items-center gap-2.5 px-4 py-3 text-left text-sm text-subtle hover:bg-canvas hover:text-ink"
          >
            <Icon name="logout" className="size-4" />
            Log out
          </button>
        </div>
      )}
    </div>
  )
}

/* ---------- Icons (inline, stroke style like lucide) ---------- */

const paths = {
  alert: <><circle cx="12" cy="12" r="9" /><path d="M12 8v5M12 16h.01" /></>,
  check: <path d="M20 6 9 17l-5-5" />,
  chevronDown: <path d="m6 9 6 6 6-6" />,
  chevronRight: <path d="m9 6 6 6-6 6" />,
  arrowLeft: <path d="M19 12H5M11 18l-6-6 6-6" />,
  arrowRight: <path d="M5 12h14M13 6l6 6-6 6" />,
  plus: <path d="M12 5v14M5 12h14" />,
  logout: <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9" />,
  file: <><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" /><path d="M14 3v5h5M9 13h6M9 17h4" /></>,
  upload: <path d="M12 16V4M7 9l5-5 5 5M4 16v3a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-3" />,
  trash: <path d="M4 7h16M10 11v6M14 11v6M5 7l1 12a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2l1-12M9 7V4h6v3" />,
  briefcase: <><rect x="3" y="7" width="18" height="13" rx="2" /><path d="M8 7V5a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2M3 13h18" /></>,
  grid: <><rect x="3" y="3" width="7" height="7" rx="1.5" /><rect x="14" y="3" width="7" height="7" rx="1.5" /><rect x="3" y="14" width="7" height="7" rx="1.5" /><rect x="14" y="14" width="7" height="7" rx="1.5" /></>,
  sparkles: <path d="M12 3l1.8 4.7L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.8zM19 15l.8 2.2L22 18l-2.2.8L19 21l-.8-2.2L16 18l2.2-.8z" />,
  clock: <><circle cx="12" cy="12" r="9" /><path d="M12 7v5l3 2" /></>,
  x: <path d="M18 6 6 18M6 6l12 12" />,
  followUp: <path d="M4 4v7a4 4 0 0 0 4 4h12M15 10l5 5-5 5" />,
  search: <><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /></>,
  mapPin: <><path d="M12 21s7-6.2 7-11.5A7 7 0 0 0 5 9.5C5 14.8 12 21 12 21z" /><circle cx="12" cy="9.5" r="2.5" /></>,
  external: <path d="M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5" />,
  link: <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />,
  dollar: <path d="M12 3v18M16.5 7.5c0-1.9-2-3-4.5-3s-4.5 1.2-4.5 3.2c0 4.6 9 2.4 9 7 0 2-2 3.3-4.5 3.3s-4.5-1.2-4.5-3" />,
  shield: <><path d="M12 3 4 6v6c0 5 3.5 8 8 9 4.5-1 8-4 8-9V6z" /><path d="m9 12 2 2 4-4" /></>,
  mail: <><rect x="3" y="5" width="18" height="14" rx="2" /><path d="m3 7 9 6 9-6" /></>,
  key: <><circle cx="8" cy="15" r="4" /><path d="m10.8 12.2 7.7-7.7M16 7l2 2M14 9l2 2" /></>,
  copy: <><rect x="9" y="9" width="12" height="12" rx="2" /><path d="M5 15V5a2 2 0 0 1 2-2h10" /></>,
  eye: <><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z" /><circle cx="12" cy="12" r="3" /></>,
  eyeOff: <path d="M3 3l18 18M10.6 5.1A10 10 0 0 1 12 5c6.5 0 10 7 10 7a17 17 0 0 1-3.2 4.1M6.6 6.6C3.8 8.4 2 12 2 12s3.5 7 10 7a9.7 9.7 0 0 0 5.4-1.6M9.9 9.9a3 3 0 0 0 4.2 4.2" />,
}
export type IconName = keyof typeof paths

export function Icon({ name, className = 'size-4' }: { name: IconName; className?: string }) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      className={className}
    >
      {paths[name]}
    </svg>
  )
}

export function GoogleIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true">
      <path fill="#4285F4" d="M22.6 12.3c0-.8-.1-1.5-.2-2.3H12v4.3h6c-.3 1.4-1.1 2.6-2.3 3.4v2.8h3.7c2.1-2 3.2-4.9 3.2-8.2z" />
      <path fill="#34A853" d="M12 23c3.1 0 5.7-1 7.6-2.8l-3.7-2.8c-1 .7-2.3 1.1-3.9 1.1-3 0-5.5-2-6.4-4.7H1.8v2.9C3.7 20.5 7.6 23 12 23z" />
      <path fill="#FBBC05" d="M5.6 13.8c-.2-.7-.4-1.4-.4-2.1s.1-1.4.4-2.1V6.7H1.8C1 8.2.6 9.9.6 11.7s.4 3.5 1.2 5l3.8-2.9z" />
      <path fill="#EA4335" d="M12 5c1.7 0 3.2.6 4.4 1.7l3.3-3.3C17.7 1.5 15.1.4 12 .4 7.6.4 3.7 2.9 1.8 6.7l3.8 2.9C6.5 7 9 5 12 5z" />
    </svg>
  )
}
