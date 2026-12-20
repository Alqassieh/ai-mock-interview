import { btn } from './styles.ts'
import { Icon, Logo, Ring, type IconName } from './ui.tsx'

const repoUrl = 'https://github.com/Alqassieh/ai-mock-interview'

const steps: { icon: IconName; title: string; text: string }[] = [
  { icon: 'upload', title: 'Upload your resume', text: 'PDF or Word. The app pulls out your skills and experience.' },
  { icon: 'search', title: 'Find a real job', text: 'Fresh US postings ranked by how well they fit you, or paste any job description.' },
  { icon: 'sparkles', title: 'Practice the interview', text: 'Questions built from that job and your resume, with follow-ups when an answer is thin.' },
]

const features: { icon: IconName; title: string; text: string }[] = [
  { icon: 'briefcase', title: 'Job fit report', text: 'Skills you have, skills you’re missing, and what to add to your resume for this role.' },
  { icon: 'followUp', title: 'Follow-up questions', text: 'A vague answer gets a follow-up, the way a real interviewer would push.' },
  { icon: 'clock', title: 'Timed answers', text: 'Each question has a clock that runs on the server, so it feels like the real thing.' },
  { icon: 'check', title: 'Feedback on every answer', text: 'A score, what you covered, what you missed, and a model answer.' },
  { icon: 'shield', title: 'Visa-aware', text: 'Flags postings that say they won’t sponsor, so you don’t waste an application.' },
  { icon: 'grid', title: 'Progress over time', text: 'See your scores improve and which question types to practice next.' },
]

/** A small static picture of the results screen for the hero. */
function Preview() {
  const tiles = [8, 5, 9, 7, 3, 8, 6, 7, 8, 9]
  const tone = (s: number) =>
    s >= 7 ? 'border-good-line bg-good-bg text-good' : s >= 4 ? 'border-okay-line bg-okay-bg text-okay' : 'border-weak-line bg-weak-bg text-weak'
  return (
    <div aria-hidden="true" className="rounded-2xl border border-line bg-white p-2 shadow-[0_24px_60px_-20px_rgba(15,23,42,0.25)]">
      <div className="flex gap-1.5 px-2 pt-1 pb-3">
        <span className="size-2.5 rounded-full bg-slate-200" />
        <span className="size-2.5 rounded-full bg-slate-200" />
        <span className="size-2.5 rounded-full bg-slate-200" />
      </div>
      <div className="flex overflow-hidden rounded-xl border border-line-soft">
        <div className="hidden w-36 shrink-0 flex-col gap-3 border-r border-line-soft bg-[#FCFCFD] p-3 sm:flex">
          <span className="text-[11px] font-semibold text-subtle">Questions</span>
          <div className="grid grid-cols-3 gap-1.5">
            {tiles.map((s, i) => (
              <span key={i} className={`flex h-7 items-center justify-center rounded-md border text-[11px] font-semibold ${i === 0 ? 'border-brand bg-brand text-white' : tone(s)}`}>
                {i + 1}
              </span>
            ))}
          </div>
        </div>
        <div className="flex min-w-0 flex-1 flex-col gap-4 p-5">
          <div className="flex items-center gap-4">
            <Ring value={7.2} max={10} size={72} stroke={7} color="#10B981" label="">
              <span className="text-lg font-extrabold">7.2</span>
            </Ring>
            <div className="min-w-0">
              <p className="text-[11px] font-semibold text-muted">Backend Engineer · Northwind Labs</p>
              <p className="mt-0.5 text-[15px] leading-snug font-bold">Solid interview, a few gaps to close</p>
            </div>
          </div>
          <div className="rounded-lg border border-okay-line bg-okay-bg p-3">
            <p className="text-[11px] font-bold text-okay">Your answer · 5/10</p>
            <p className="mt-1 text-xs leading-relaxed text-ink">I’d store the token in localStorage and send it with every request.</p>
          </div>
          <div className="rounded-lg border border-brand-line bg-white p-3">
            <p className="flex items-center gap-1.5 text-[11px] font-bold text-brand">
              <Icon name="followUp" className="size-3" />
              Follow-up
            </p>
            <p className="mt-1 text-xs leading-relaxed text-ink">What happens to that token if the site has an XSS bug?</p>
          </div>
        </div>
      </div>
    </div>
  )
}

export default function Landing() {
  return (
    <div className="min-h-screen bg-white">
      <header className="mx-auto flex h-16 max-w-[1100px] items-center justify-between px-6 sm:px-8">
        <Logo compact />
        <nav className="flex items-center gap-2 whitespace-nowrap">
          <a href="#/login" className={btn.ghost}>
            Log in
          </a>
          <a href="#/signup" className={`${btn.primary} h-9 px-4 text-sm`}>
            Get started
          </a>
        </nav>
      </header>

      <main>
        <section className="mx-auto grid max-w-[1100px] items-center gap-12 px-6 pt-14 pb-20 sm:px-8 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.05fr)] lg:pt-20">
          <div>
            <p className="inline-flex items-center gap-2 rounded-full border border-brand-line bg-brand-soft px-3 py-1 text-[13px] font-semibold text-brand">
              <Icon name="sparkles" className="size-3.5" />
              Interview practice built from your resume
            </p>
            <h1 className="mt-5 text-[40px] leading-[1.08] font-bold tracking-[-0.04em] sm:text-[54px]">
              Practice the interview for the job you actually want.
            </h1>
            <p className="mt-5 max-w-[520px] text-lg leading-relaxed text-subtle">
              Find a real job that fits your resume, then answer questions written for that exact role. An AI interviewer follows up when you’re vague and tells you what a strong answer looks like.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <a href="#/signup" className={btn.primary}>
                Start practicing
                <Icon name="arrowRight" className="size-4" />
              </a>
              <a href={repoUrl} target="_blank" rel="noopener noreferrer" className={btn.secondary}>
                View the code
              </a>
            </div>
          </div>
          <Preview />
        </section>

        <section className="border-t border-line bg-canvas">
          <div className="mx-auto max-w-[1100px] px-6 py-20 sm:px-8">
            <h2 className="text-[30px] font-bold tracking-[-0.03em]">How it works</h2>
            <ol className="mt-10 grid gap-6 md:grid-cols-3">
              {steps.map((s, i) => (
                <li key={s.title} className="rounded-2xl border border-line bg-white p-6">
                  <div className="flex items-center gap-3">
                    <span className="flex size-10 items-center justify-center rounded-xl bg-brand-soft text-brand">
                      <Icon name={s.icon} className="size-5" />
                    </span>
                    <span className="text-[13px] font-semibold text-muted">Step {i + 1}</span>
                  </div>
                  <h3 className="mt-5 text-lg font-bold tracking-[-0.02em]">{s.title}</h3>
                  <p className="mt-2 text-[15px] leading-relaxed text-subtle">{s.text}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        <section className="mx-auto max-w-[1100px] px-6 py-20 sm:px-8">
          <h2 className="text-[30px] font-bold tracking-[-0.03em]">What you get</h2>
          <div className="mt-10 grid gap-x-10 gap-y-9 sm:grid-cols-2 lg:grid-cols-3">
            {features.map((f) => (
              <div key={f.title} className="border-t border-line pt-6">
                <Icon name={f.icon} className="size-5 text-brand" />
                <h3 className="mt-4 text-[17px] font-bold">{f.title}</h3>
                <p className="mt-2 text-[15px] leading-relaxed text-subtle">{f.text}</p>
              </div>
            ))}
          </div>
        </section>

        <section className="mx-auto max-w-[1100px] px-6 pb-20 sm:px-8">
          <div className="flex flex-col items-start gap-6 rounded-3xl bg-ink px-8 py-12 text-white sm:px-12 md:flex-row md:items-center md:justify-between">
            <div>
              <h2 className="text-[28px] font-bold tracking-[-0.03em]">Your next interview is a practice run away.</h2>
              <p className="mt-2 text-[15px] text-slate-300">Free to use. It’s a portfolio project, so please don’t upload anything sensitive.</p>
            </div>
            <a href="#/signup" className={`${btn.primary} shrink-0`}>
              Create an account
            </a>
          </div>
        </section>
      </main>

      <footer className="border-t border-line">
        <div className="mx-auto flex max-w-[1100px] flex-wrap items-center justify-between gap-4 px-6 py-8 text-[13px] text-muted sm:px-8">
          <span>Built by Omar Alqassieh</span>
          <a href={repoUrl} target="_blank" rel="noopener noreferrer" className="font-medium hover:text-ink">
            GitHub
          </a>
        </div>
      </footer>
    </div>
  )
}
