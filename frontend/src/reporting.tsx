import { fixed } from './format'
import { t, locale } from './locale'
import { quantity } from './format'
import { useEffect, useState } from 'react'
import { RefreshCw } from 'lucide-react'
import { useData } from './useData'
import { api } from './session'
import './reporting.css'

type Metrics = {
    incidents: number
    workOrders: number
    overdue: number
    downtimeHours: number | null
    mttrHours: number | null
    mtbfHours: number | null
    costs: Record<string, number> | null
}

const hours = (value: number | null) => value == null ? 'N/A' : fixed(value) + ' ' + t('h')
const today = () => new Date().toISOString().slice(0, 10)

export function Dashboard({ managed }: { managed: string[] }) {
    const sites = useData<{ id: string; name: string }[]>('/access/factories')
    const options = sites.data?.filter(s => managed.includes(s.id))
    const [selected, select] = useState('')
    const [from, start] = useState(() => today().slice(0, 8) + '01')
    const [to, end] = useState(today)
    const id = selected || options?.[0]?.id
    const valid = from && to && from <= to
    const { data, error } = useData<Metrics>(id && valid ? '/factories/' + id + '/dashboard?from=' + from + '&to=' + to : '')
    if (!id) return <p>{t(sites.error || (sites.data ? 'No active factories.' : 'Loading factories…'))}</p>
    return <section className="reports">
        <div className="reportFilters">
            <label>{t("Factory")}<select value={id} onChange={e => select(e.target.value)}>
                {options?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select></label>
            <label>{t("From (UTC)")}<input type="date" value={from} max={to} onChange={e => start(e.target.value)} /></label>
            <label>{t("Through (UTC)")}<input type="date" value={to} min={from} onChange={e => end(e.target.value)} /></label>
        </div>
        {!valid ? <p role="alert">{t("Choose a valid date range.")}</p> : error ? <p role="alert">{t(error)}</p> : !data ?
            <p className="loading" role="status">{t("Loading metrics…")}</p> : <>
            <div className="metrics">
                {[
                    ['Incidents', data.incidents, 'Reported in range'],
                    ['Work orders', data.workOrders, 'Created in range'],
                    ['Overdue', data.overdue, 'Due in range and still unfinished'],
                    ['Confirmed downtime', hours(data.downtimeHours), 'Overlaps counted once per asset'],
                    ['MTTR', hours(data.mttrHours), 'Mean downtime per accepted corrective repair'],
                    ['MTBF', hours(data.mtbfHours), 'Operating time is unavailable'],
                ].map(([label, value, note]) => <article key={label} className="panel">
                    {t(String(label))}<strong>{typeof value === 'number' ? quantity(value) : value}</strong>
                    {typeof value === 'number' && <div className="scale" aria-hidden="true">
                        <div style={{ width: 100 * value / Math.max(1, data.incidents, data.workOrders, data.overdue) + '%' }} />
                    </div>}
                    <small>{t(String(note))}</small>
                </article>)}
            </div>
            <article className="panel">
                {t("Maintenance cost")}
                {data.costs ? Object.entries(data.costs).map(([currency, amount]) =>
                    <strong key={currency}>{currency} {quantity(amount)}</strong>
                ) : <strong>N/A</strong>}
                <small>{t("Recorded labor and net parts on orders accepted in range. Returns can change totals until closure.")}</small>
            </article>
            <p>{t("N/A indicates insufficient evidence or a missing labor rate.")}</p>
        </>}
    </section>
}

type Entry = {
    id: number
    factory: string | null
    entityId: string
    at: string
    entity: string
    actor: string
    action: string
    read: boolean
    kind: string
}

// The inbox endpoint filters by actor and factory, then returns at most 50 rows.
export function useUnread(actor: string | undefined, revision: number) {
    const [result, setResult] = useState<{ actor: string; count: number }>()
    useEffect(() => {
        if (!actor) { setResult(undefined); return }
        const owner = actor
        const controller = new AbortController()
        const { signal } = controller
        let pending = false
        async function update() {
            if (pending || document.hidden) return
            pending = true
            try {
                let count = 0
                let cursor = ''
                while (!signal.aborted) {
                    const rows: Entry[] = await api('/notifications?unread=true' + cursor, 'GET', undefined, undefined, signal)
                    count += rows.length
                    if (rows.length < 50) break
                    const next = '&before=' + rows[49].id
                    if (next === cursor) throw new Error('Invalid inbox cursor')
                    cursor = next
                }
                if (!signal.aborted) setResult({ actor: owner, count })
            } catch {
                if (!signal.aborted) setResult(undefined)
            } finally { pending = false }
        }
        update()
        const timer = setInterval(update, 30000)
        document.addEventListener('visibilitychange', update)
        return () => {
            controller.abort()
            clearInterval(timer)
            document.removeEventListener('visibilitychange', update)
        }
    }, [actor, revision])
    return result?.actor === actor ? result?.count : undefined
}

export function Activity({ audit, onMarked }: { audit: boolean; onMarked: () => void }) {
    const [query, filter] = useState('')
    const [pages, navigate] = useState<number[]>([])
    const [revision, reload] = useState(0)
    const [failure, fail] = useState('')
    const before = pages.at(-1)
    const path = (audit ? '/audit?' : '/notifications?') + query + (before ? '&before=' + before : '')
    const { data, error } = useData<Entry[]>(path, revision)
    useEffect(() => {
        if (audit || before) return
        const timer = setInterval(() => reload(n => n + 1), 10000)
        return () => clearInterval(timer)
    }, [audit, before])
    function apply(value: string) {
        filter(value)
        navigate([])
        reload(n => n + 1)
    }
    async function mark(item: Entry) {
        fail('')
        try {
            await api('/notifications/' + item.id, 'PUT', { read: !item.read })
            onMarked()
            reload(n => n + 1)
        } catch (e) { fail((e as Error).message) }
    }
    return <section className="reports">
        {audit ? <form className="reportFilters" onSubmit={e => {
            e.preventDefault()
            const params = new URLSearchParams()
            new FormData(e.currentTarget).forEach((value, key) => {
                if (String(value).trim()) params.set(key, String(value).trim())
            })
            apply(params.toString())
        }} onReset={() => apply('')}>
            {Object.entries({ factory: 'Factory ID', actor: 'Actor ID', entity: 'Entity type', entityId: 'Entity ID',
                action: 'Action', from: 'From (UTC)', to: 'Through (UTC)' }).map(([key, label]) =>
                <label key={key}>{t(String(label))}<input name={key} type={['from', 'to'].includes(key) ? 'date' : 'text'} /></label>)}
            <div className="tools"><button className="primary">{t("Apply filters")}</button><button type="reset">{t("Clear")}</button></div>
        </form> : <div className="tools">
            <label className="check"><input type="checkbox" onChange={e => apply(e.target.checked ? 'unread=true' : '')} />{t("Unread only")}</label>
            <button onClick={() => apply(query)}><RefreshCw /> {t("Refresh")}</button>
        </div>}
        {(error || failure) && <p role="alert">{t(error || failure)}</p>}
        {!data && !error && <p className="loading" role="status">{t("Loading…")}</p>}
        {data?.length === 0 && <p className="empty" role="status">{audit ? t("No matching events.") : t("No notifications here.")}</p>}
        {data?.map(item => <article className="panel activityItem" key={item.id} data-unread={!audit && !item.read}>
            <div>
                <b>{audit ? item.entity + ' · ' + item.action : t(item.kind)}</b>
                <small>{new Date(item.at).toLocaleString(locale(), { timeZone: 'UTC', timeZoneName: 'short' })}</small>
                <small>{t("Entity ·")} {item.entityId}</small>
                <small>{t("Factory ·")} {item.factory || t("Global")}</small>
                {audit && <small>{t("Actor ·")} {item.actor}</small>}
            </div>
            {!audit && <button onClick={() => mark(item)}>{item.read ? t("Mark unread") : t("Mark read")}</button>}
        </article>)}
        <footer>
            {!!before && <button onClick={() => navigate(pages.slice(0, -1))}>{t("Newer")}</button>}
            {data?.length === 50 && <button onClick={() => navigate([...pages, data[49].id])}>{t("Older")}</button>}
        </footer>
    </section>
}
