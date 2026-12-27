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

const hours = (value: number | null) => value == null ? 'N/A' : value.toFixed(2) + ' h'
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
    if (!id) return <p>{sites.error || (sites.data ? 'No active factories.' : 'Loading factories…')}</p>
    return <section className="reports">
        <div className="reportFilters">
            <label>Factory<select value={id} onChange={e => select(e.target.value)}>
                {options?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select></label>
            <label>From (UTC)<input type="date" value={from} max={to} onChange={e => start(e.target.value)} /></label>
            <label>Through (UTC)<input type="date" value={to} min={from} onChange={e => end(e.target.value)} /></label>
        </div>
        {!valid ? <p role="alert">Choose a valid date range.</p> : error ? <p role="alert">{error}</p> : !data ?
            <p className="loading" role="status">Loading metrics…</p> : <>
            <div className="metrics">
                {[
                    ['Incidents', data.incidents, 'Reported in range'],
                    ['Work orders', data.workOrders, 'Created in range'],
                    ['Overdue', data.overdue, 'Due in range and still unfinished'],
                    ['Confirmed downtime', hours(data.downtimeHours), 'Overlaps counted once per asset'],
                    ['MTTR', hours(data.mttrHours), 'Mean downtime per accepted corrective repair'],
                    ['MTBF', hours(data.mtbfHours), 'Operating time is unavailable'],
                ].map(([label, value, note]) => <article key={label} className="panel">
                    {label}<strong>{value}</strong><small>{note}</small>
                </article>)}
            </div>
            <article className="panel">
                Maintenance cost
                {data.costs ? Object.entries(data.costs).map(([currency, amount]) =>
                    <strong key={currency}>{currency} {quantity(amount)}</strong>
                ) : <strong>N/A</strong>}
                <small>Recorded labor and net parts on orders accepted in range. Returns can change totals until closure.</small>
            </article>
            <p>N/A indicates insufficient evidence or a missing labor rate.</p>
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

export function Activity({ audit }: { audit: boolean }) {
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
                <label key={key}>{label}<input name={key} type={['from', 'to'].includes(key) ? 'date' : 'text'} /></label>)}
            <div className="tools"><button className="primary">Apply filters</button><button type="reset">Clear</button></div>
        </form> : <div className="tools">
            <label className="check"><input type="checkbox" onChange={e => apply(e.target.checked ? 'unread=true' : '')} />Unread only</label>
            <button onClick={() => apply(query)}><RefreshCw /> Refresh</button>
        </div>}
        {(error || failure) && <p role="alert">{error || failure}</p>}
        {!data && !error && <p className="loading" role="status">Loading…</p>}
        {data?.length === 0 && <p className="empty" role="status">{audit ? 'No matching events.' : 'No notifications here.'}</p>}
        {data?.map(item => <article className="panel activityItem" key={item.id} data-unread={!audit && !item.read}>
            <div>
                <b>{audit ? item.entity + ' · ' + item.action : item.kind}</b>
                <small>{new Date(item.at).toUTCString()}</small>
                <small>Entity · {item.entityId}</small>
                <small>Factory · {item.factory || 'Global'}</small>
                {audit && <small>Actor · {item.actor}</small>}
            </div>
            {!audit && <button onClick={() => mark(item)}>{item.read ? 'Mark unread' : 'Mark read'}</button>}
        </article>)}
        <footer>
            {!!before && <button onClick={() => navigate(pages.slice(0, -1))}>Newer</button>}
            {data?.length === 50 && <button onClick={() => navigate([...pages, data[49].id])}>Older</button>}
        </footer>
    </section>
}
