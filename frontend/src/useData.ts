import { useEffect, useState } from 'react'
import { api } from './session'

export function useData<T>(path: string, revision = 0, load: (url: string) => Promise<T> = api<T>): { data?: T; error?: string } {
    const [result, set] = useState<{ path: string; revision: number; data?: T; error?: string }>()
    useEffect(() => {
        let live = true
        if (path) load(path).then(data => {
            if (live) set({ path, revision, data })
        }).catch(e => { if (live) set({ path, revision, error: e.message }) })
        return () => { live = false }
    }, [path, revision, load])
    return result?.path === path && result.revision === revision ? result : {}
}
