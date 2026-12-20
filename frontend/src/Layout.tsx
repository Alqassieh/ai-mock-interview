import type { ReactNode } from 'react'
import { useEffect, useState } from 'react'
import { AccountMenu, Logo, LogoMark, Spinner, type User } from './ui.tsx'

export type Section = 'dashboard' | 'jobs' | 'resumes' | null

/** The navbar page frame used everywhere except the interview itself. */
export function AppShell({
  user,
  section,
  onSignOut,
  children,
}: {
  user: User
  section: Section
  onSignOut: () => void
  children: ReactNode
}) {
  const link = (target: Section, href: string, label: string) => (
    <a
      href={href}
      aria-current={section === target ? 'page' : undefined}
      className={`text-sm font-medium transition-colors ${
        section === target ? 'text-ink' : 'text-muted hover:text-ink'
      }`}
    >
      {label}
    </a>
  )
  return (
    <div className="min-h-screen bg-white">
      <header className="border-b border-line">
        <div className="mx-auto flex h-16 max-w-[1100px] items-center justify-between gap-4 px-5 sm:gap-6 sm:px-8">
          <div className="flex items-center gap-5 sm:gap-10">
            <a href="#/" aria-label="ClickView, dashboard">
              <Logo compact />
            </a>
            <nav className="flex gap-4 whitespace-nowrap sm:gap-7">
              {link('dashboard', '#/', 'Dashboard')}
              {link('jobs', '#/jobs', 'Find jobs')}
              {link('resumes', '#/resumes', 'Resumes')}
            </nav>
          </div>
          <AccountMenu user={user} onSignOut={onSignOut} />
        </div>
      </header>
      <main className="mx-auto max-w-[1100px] px-6 pt-12 pb-20 sm:px-8 sm:pt-14">{children}</main>
    </div>
  )
}

export function PageHeader({ title, subtitle, action }: { title: ReactNode; subtitle?: ReactNode; action?: ReactNode }) {
  return (
    <div className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-6 gap-y-4">
      <h1 className="text-[32px] leading-tight font-bold tracking-[-0.035em] break-words sm:text-[40px]">{title}</h1>
      {/* The action lines up with the title, not with the block as a whole. */}
      {action && <div className="col-span-2 row-start-3 sm:col-span-1 sm:col-start-2 sm:row-start-1">{action}</div>}
      {subtitle && <p className="col-span-2 row-start-2 -mt-2 text-base text-muted sm:col-span-1">{subtitle}</p>}
    </div>
  )
}

/** Sidebar + top bar frame for the interview and its results (the navbar is hidden there). */
export function FocusShell({
  sidebar,
  topLeft,
  topRight,
  progress,
  children,
}: {
  sidebar: ReactNode
  topLeft: ReactNode
  topRight?: ReactNode
  progress?: number
  children: ReactNode
}) {
  return (
    <div className="flex min-h-screen flex-col bg-white md:flex-row">
      <aside className="flex shrink-0 flex-col gap-4 border-b border-line bg-[#FCFCFD] px-5 py-4 md:w-[232px] md:gap-7 md:border-r md:border-b-0 md:py-6">
        <a href="#/" aria-label="ClickView, dashboard" className="hidden self-start md:block">
          <Logo size={26} />
        </a>
        {sidebar}
      </aside>
      <section className="flex min-w-0 flex-1 flex-col">
        <div className="flex h-14 items-center justify-between gap-4 border-b border-line px-5 sm:px-10 md:h-16">
          <div className="flex min-w-0 items-center gap-3">{topLeft}</div>
          {topRight}
        </div>
        {progress !== undefined && (
          <div className="h-1 bg-line-soft">
            <div className="h-1 bg-brand transition-[width] duration-500" style={{ width: `${progress * 100}%` }} />
          </div>
        )}
        <div className="flex flex-1 justify-center px-5 pt-6 pb-16 sm:px-10 sm:pt-12">
          <div className="w-full max-w-[760px]">{children}</div>
        </div>
      </section>
    </div>
  )
}

export function SidebarLabel({ children }: { children: ReactNode }) {
  return <p className="mb-3 hidden text-[13px] font-semibold text-subtle md:block">{children}</p>
}

const analyzingSteps = ['Reading your resume…', 'Matching it to the role…', 'Finding keywords and gaps…', 'Planning your interview…']

/** Shown while an interview is being created; the status lines cycle while the AI works. */
export function AnalyzingScreen({ forWhat }: { forWhat: React.ReactNode }) {
  const [step, setStep] = useState(0)
  useEffect(() => {
    const timer = window.setInterval(() => setStep((i) => Math.min(i + 1, analyzingSteps.length - 1)), 4000)
    return () => window.clearInterval(timer)
  }, [])
  return (
    <div role="status" className="flex min-h-[420px] flex-col items-center justify-center gap-6 text-center">
      <div className="relative">
        <LogoMark size={56} />
        <Spinner className="absolute -inset-3 size-[80px] border-[3px]" />
      </div>
      <div>
        <p className="text-xl font-bold tracking-[-0.02em]">{analyzingSteps[step]}</p>
        <p className="mt-2 text-sm text-muted">
          Building an interview for {forWhat}. This can take up to a minute.
        </p>
      </div>
    </div>
  )
}
