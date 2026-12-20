/** Types for the job-matching API (see docs/development.md). */

export type Sponsorship = 'ok' | 'blocked' | 'unknown'

export type JobMatch = {
  id: string
  company: string
  companyDomain: string | null
  title: string
  location: string
  isRemote: boolean
  postedAt: string
  url: string
  minYears: number | null
  salary: string | null
  sponsorship: Sponsorship
  skills: string[]
  fitScore: number
  matchedSkills: string[]
  missingSkills: string[]
  reasons: string[]
}

export type JobDetail = JobMatch & { descriptionText: string }

export type MatchesResponse = { items: JobMatch[]; total: number; lastScanAt: string | null }

export type FitReport = {
  summary: string
  strengths: string[]
  gaps: string[]
  experience: { asked: string; yours: string; verdict: string }
  resumeTips: string[]
}

/** The job an interview was made for, when there is one. */
export type InterviewJob = { id: string; company: string; title: string; url: string } | null

export type JobSearch = {
  resumeId: string
  title: string
  postedWithinHours: number
  level: 'any' | 'intern' | 'junior' | 'mid'
  needsSponsorship: boolean
}

const searchKey = 'job-search'

/** The last search, so going back from a job keeps the list. */
export function loadSearch(): Partial<JobSearch> {
  try {
    return JSON.parse(sessionStorage.getItem(searchKey) ?? '{}')
  } catch {
    return {}
  }
}

export function saveSearch(search: JobSearch) {
  try {
    sessionStorage.setItem(searchKey, JSON.stringify(search))
  } catch {
    // Storage can be unavailable (private mode); the search just isn't remembered.
  }
}

export function timeAgo(iso: string): string {
  const minutes = Math.max(0, Math.round((Date.now() - new Date(iso).getTime()) / 60000))
  if (minutes < 60) return `${minutes || 1}m ago`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `${hours}h ago`
  const days = Math.round(hours / 24)
  return `${days}d ago`
}
