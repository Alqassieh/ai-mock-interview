import { btn } from './styles.ts'
import { LogoMark } from './ui.tsx'

export default function NotFound() {
  return (
    <div className="flex min-h-[460px] flex-col items-center justify-center gap-5 text-center">
      <LogoMark size={48} />
      <div>
        <p className="text-[13px] font-semibold text-brand">404</p>
        <h1 className="mt-1 text-[32px] font-bold tracking-[-0.03em]">This page doesn’t exist</h1>
        <p className="mt-2 text-[15px] text-muted">The link may be wrong, or the page was moved.</p>
      </div>
      <a href="#/" className={btn.primary}>
        Go to the dashboard
      </a>
    </div>
  )
}
