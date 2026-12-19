import { toError } from './api.ts'

export type Resume = { id: string; fileName: string; uploadedAt: string }
export type ResumeDetail = Resume & { extractedText: string }

const maxFileSize = 5 * 1024 * 1024

// fetch can't report upload progress, XMLHttpRequest can.
export function uploadFile(file: File, onProgress: (percent: number) => void): Promise<Resume> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    xhr.open('POST', '/api/resumes')
    xhr.upload.onprogress = (e) => {
      if (e.lengthComputable) onProgress(Math.round((e.loaded / e.total) * 100))
    }
    xhr.onload = () => {
      if (xhr.status === 201) resolve(JSON.parse(xhr.responseText))
      else reject(toError(xhr.status, xhr.responseText))
    }
    xhr.onerror = () => reject(new Error('Could not reach the server'))
    const form = new FormData()
    form.append('file', file)
    xhr.send(form)
  })
}

// Catches obvious mistakes before uploading. The API checks everything again.
export function findProblem(files: File[]): string | null {
  if (files.length !== 1) return 'Upload one file at a time.'
  if (!/\.(pdf|docx)$/i.test(files[0].name)) return 'Only PDF and DOCX files are accepted.'
  if (files[0].size === 0) return 'The file is empty. Choose a PDF or DOCX file.'
  if (files[0].size > maxFileSize) return 'The file is larger than 5 MB.'
  return null
}

