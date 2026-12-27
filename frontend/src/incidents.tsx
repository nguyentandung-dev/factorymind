import { date } from './format'
import { useState } from 'react'
import { ArrowLeft, Camera, ChevronLeft, ChevronRight, Download, Plus, RefreshCw, Search } from 'lucide-react'
import { api, downloadPhoto } from './session'
import { useData } from './useData'
import { Dialog, Form } from './forms'
import { CreateOrder, OrderDetail } from './workOrders'
import { IncidentAssistance } from './incidentAssistance'
import './incidents.css'

type Grant = { factoryId: string | null; role: string }
type Site = { id: string; name: string }
type Machine = Site & { code: string; line: string; status: string }
type Page<T> = { items: T[]; total: number }
type Report = {
    id: string; code: string; assetId: string; assetCode: string; assetName: string; location: string; status: string
    description: string; reporter: string; reporterId: string; reportedAt: string; detectedAt: string
    productionStopped: boolean; priority: string | null
}
type Detail = {
    report: Report; version: string; photos: string[]; category?: string; slaTarget?: string
    notes?: string; originalCode?: string
    history: { actor: string; at: string; reason: string; from?: string; to: string; action: string;
        workOrderId?: string; workOrderCode?: string }[]
}
type Roles = { operator: boolean; supervisor: boolean }
const instant = (data: FormData, key: string) => new Date(String(data.get(key))).toISOString()
function localTime() {
    const now = new Date()
    return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
}
const states = ['REPORTED', 'TRIAGED', 'LINKED_TO_WORK_ORDER', 'RESOLVED', 'CLOSED', 'REJECTED', 'DUPLICATE']
const options = (values: string[]) => values.map(value => <option key={value}>{value}</option>)

export function Incidents({ grants, actor }: { grants: Grant[]; actor: string }) {
    const sites = useData<Site[]>('/access/factories')
    const [selected, select] = useState('')
    if (sites.error) return <p role="alert">{sites.error}</p>
    if (!sites.data) return <p>Loading factories…</p>
    const allowed = sites.data.filter(site => grants.some(g => g.factoryId === site.id))
    const site = selected || allowed[0]?.id
    if (!site) return <p>No active factory grants.</p>
    const roles = grants.filter(g => g.factoryId === site).map(g => g.role)
    return <section className="incidents">
        <label className="site-choice">Factory
            <select value={site} onChange={e => select(e.target.value)}>
                {allowed.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select>
        </label>
        <Queue key={site} root={'/factories/' + site} actor={actor}
            operator={roles.includes('Operator')} supervisor={roles.includes('Supervisor')} />
    </section>
}

function Queue({ root, actor, operator, supervisor }: Roles & { root: string; actor: string }) {
    const path = root + '/incidents'
    const [revision, setRevision] = useState(0)
    const [id, open] = useState('')
    const [adding, add] = useState(false)
    const [q, search] = useState('')
    const [status, filter] = useState('')
    const [order, showOrder] = useState('')
    const [filters, setFilters] = useState({ assetId: '', priority: '', from: '', to: '' })
    const [page, setPage] = useState(1)
    const [cutoff, pin] = useState('')
    const turn = (n: number) => { setPage(n); if (n === 1) pin('') }
    const refresh = () => { turn(1); setRevision(r => r + 1) }
    const update = (key: keyof typeof filters, value: string) => {
        setFilters({ ...filters, [key]: value })
        turn(1)
    }
    const params = new URLSearchParams({ q, page: String(page), size: '12' })
    if (status) params.set('status', status)
    if (cutoff) params.set('asOf', cutoff)
    Object.entries(filters).forEach(([key, value]) => { if (value) params.set(key, value) })
    const machines = useData<(Site & { code: string })[]>(path + '/assets', revision)
    const list = useData<Page<Report> & { asOf: string }>(id ? '' : path + '?' + params, revision)
    const detail = useData<Detail>(id ? path + '/' + id : '', revision)
    const error = list.error || detail.error || machines.error
    if (order) return <OrderDetail root={root} id={order} manage={supervisor} backLabel="Back to incident"
        back={() => { showOrder(''); refresh() }} />
    return <>
        <div className="toolbar">
            {id ? <button className="link" onClick={() => open('')}><ArrowLeft />Back to incidents</button> :
                <h2>{supervisor ? 'Factory reports' : 'My reports'}</h2>}
            <button aria-label="Refresh incidents" onClick={refresh}><RefreshCw /></button>
            {!id && operator && <button className="primary" onClick={() => add(true)}><Plus />Report incident</button>}
        </div>
        {!error && !(id ? detail.data : list.data) && <p role="status" className="loading">Loading incidents...</p>}
        {error && <p role="alert">{error}</p>}
        {id ? detail.data && <IncidentDetail item={detail.data} root={root} showOrder={showOrder} path={path + '/' + id} refresh={refresh}
            operator={operator && actor === detail.data.report.reporterId} supervisor={supervisor} /> : <>
            <div className="toolbar">
                <div className="search"><Search /><input aria-label="Search incidents" placeholder="Code, asset or description"
                    value={q} maxLength={160} onChange={e => { search(e.target.value); turn(1) }} /></div>
                <select aria-label="Incident status" value={status} onChange={e => { filter(e.target.value); turn(1) }}>
                    <option value="">All statuses</option>{options(states)}
                </select>
            </div>
            <div className="incident-filters">
                <label>Equipment<select value={filters.assetId} onChange={e => update('assetId', e.target.value)}>
                    <option value="">All assets</option>
                    {machines.data?.map(a => <option value={a.id} key={a.id}>{a.code} · {a.name}</option>)}
                </select></label>
                <label>Priority<select value={filters.priority} onChange={e => update('priority', e.target.value)}>
                    <option value="">All priorities</option>{options(['Low', 'Medium', 'High', 'Critical', 'Unrated'])}
                </select></label>
                <label>Detected from (UTC)<input type="date" value={filters.from} onChange={e => update('from', e.target.value)} /></label>
                <label>Through (UTC)<input type="date" min={filters.from} value={filters.to} onChange={e => update('to', e.target.value)} /></label>
                <button onClick={() => { search(''); filter(''); setFilters({ assetId: '', priority: '', from: '', to: '' }); refresh() }}>Clear filters</button>
            </div>
            {list.data && <div className="panel">
                {list.data.items.map(r => <button key={r.id} className="incident-row" onClick={() => open(r.id)}>
                    <span><strong>{r.assetCode} · {r.assetName}</strong><small>{r.code}</small></span>
                    <span className="symptom">{r.description}</span>
                    <span><span className={'badge ' + r.status}>{r.status}</span>
                        <small>{date(r.detectedAt)}</small></span>
                    <span>{r.priority || 'Unrated'}{r.productionStopped && <small className="halt">Production stopped</small>}</span>
                </button>)}
                {!list.data.items.length && <p className="empty">No matching incidents.</p>}
                <footer>{list.data.total} incidents · Page {page}<div>
                    <button aria-label="Previous page" disabled={page === 1} onClick={() => setPage(page - 1)}><ChevronLeft /></button>
                    <button aria-label="Next page" disabled={page * 12 >= list.data.total}
                        onClick={() => { pin(list.data!.asOf); setPage(page + 1) }}><ChevronRight /></button>
                </div></footer>
            </div>}
        </>}
        {adding && <Dialog title="Report incident" close={() => add(false)}>
            <ReportForm root={root} done={newId => { add(false); search(''); filter(''); turn(1); open(newId); refresh() }} />
        </Dialog>}
    </>
}

function ReportForm({ root, done }: { root: string; done: (id: string) => void }) {
    const [q, search] = useState('')
    const [page, turn] = useState(1)
    const assets = useData<Page<Machine>>(root + '/assets?size=50&page=' + page + '&q=' + encodeURIComponent(q))
    return <Form label="Submit report" done={() => {}} submit={async data => {
        const created = await api<Report>(root + '/incidents', 'POST', {
            assetId: data.get('asset'), description: data.get('description'),
            detectedAt: instant(data, 'detected'), productionStopped: data.get('stopped') === 'yes',
        })
        done(created.id)
    }}>
        <label>Find equipment<input type="search" value={q} maxLength={160} placeholder="Asset code or name"
            onChange={e => { search(e.target.value); turn(1) }} /></label>
        {assets.error && <p role="alert">{assets.error}</p>}
        <label>Asset<select key={page + ':' + q} name="asset" required defaultValue="">
            <option value="">Select active equipment</option>
            {assets.data?.items.filter(a => a.status !== 'Retired').map(a =>
                <option value={a.id} key={a.id}>{a.code} · {a.name} · {a.line}</option>)}
        </select></label>
        {assets.data && assets.data.total > 50 && <div className="tools">
            <button type="button" disabled={page === 1} onClick={() => turn(page - 1)}>Previous assets</button>
            <button type="button" disabled={page * 50 >= assets.data.total} onClick={() => turn(page + 1)}>More assets</button>
        </div>}
        <label>Description<textarea required name="description" maxLength={4000} rows={4} /></label>
        <label>Detected time<input type="datetime-local" name="detected" required defaultValue={localTime()} /></label>
        <label>Production stopped<select name="stopped" required defaultValue="">
            <option value="">Select impact</option><option value="yes">Yes</option><option value="no">No</option>
        </select></label>
        <small>Time is local. Attach photos after submitting the report.</small>
    </Form>
}

function IncidentDetail({ item, root, showOrder, path, operator, supervisor, refresh }: Roles & {
    root: string; showOrder: (id: string) => void
    item: Detail; path: string; refresh: () => void
}) {
    const [dialog, show] = useState('')
    const [error, fail] = useState('')
    const r = item.report
    const reported = r.status === 'REPORTED'
    const close = () => show('')
    const done = () => { close(); refresh() }
    return <>
        <div className="incident-card panel">
            <small>{r.code}</small>
            <div className="toolbar"><h2>{r.assetCode} · {r.assetName}</h2>
                <span className={'badge ' + r.status}>{r.status}</span></div>
            <p className="incident-description">{r.description}</p>
            <dl className="asset-facts">
                <div><dt>Detected</dt><dd>{date(r.detectedAt)}</dd></div>
                <div><dt>Location at report</dt><dd>{r.location}</dd></div>
                <div><dt>Production stopped</dt><dd className={r.productionStopped ? 'halt' : ''}>{r.productionStopped ? 'Yes' : 'No'}</dd></div>
                <div><dt>Reported by</dt><dd>{r.reporter} · {date(r.reportedAt)}</dd></div>
                {item.slaTarget && <>
                    <div><dt>Category</dt><dd>{item.category}</dd></div>
                    <div><dt>Priority</dt><dd>{r.priority}</dd></div>
                    <div><dt>SLA target</dt><dd>{date(item.slaTarget)}</dd></div>
                    <div><dt>Triage notes</dt><dd>{item.notes}</dd></div>
                </>}
                {item.originalCode && <div><dt>Original incident</dt><dd>{item.originalCode}</dd></div>}
            </dl>
            {supervisor && ['TRIAGED', 'LINKED_TO_WORK_ORDER'].includes(r.status) &&
                <button className="primary" onClick={() => show('Create work order')}>
                    <Plus />{r.status === 'TRIAGED' ? 'Create work order' : 'Create another work order'}
                </button>}
            {supervisor && (reported || r.status === 'TRIAGED') && <div className="toolbar">
                {reported && <button className="primary" onClick={() => show('Triage')}>Triage</button>}
                <button onClick={() => show('Mark duplicate')}>Mark duplicate</button>
                <button className="danger" onClick={() => show('Reject')}>Reject</button>
            </div>}
            {supervisor && <IncidentAssistance key={item.version} path={path} status={r.status} version={item.version}
                refresh={refresh} showOrder={showOrder} />}
            <div className="toolbar"><strong>Photos ({item.photos.length})</strong>
                {item.photos.map((id, i) => <button key={id} onClick={() => downloadPhoto(path, id).catch(e => fail(e.message))}>
                    <Download />Photo {i + 1}
                </button>)}
                {operator && reported && item.photos.length < 5 &&
                    <button onClick={() => show('Attach photo')}><Camera />Attach photo</button>}
            </div>
            {error && <p role="alert">{error}</p>}
        </div>
        <h2>Incident history</h2>
        <ol className="events panel">{item.history.map((event, i) => <li key={i}>
            <small>{date(event.at)} · {event.actor}</small>
            <strong>{event.action === 'PHOTO' ? 'Photo uploaded' : (event.from ? event.from + ' → ' : '') + event.to}</strong>
            <p>{event.reason}</p>
            {event.workOrderId && (supervisor ?
                <button className="link" onClick={() => showOrder(event.workOrderId!)}>{event.workOrderCode}</button> :
                <span>{event.workOrderCode}</span>)}
        </li>)}</ol>
        {dialog && <Dialog title={dialog} close={close}>
            {dialog === 'Create work order' ? <CreateOrder root={root} source={r} created={showOrder} /> :
            dialog === 'Attach photo' ? <Form label="Upload photo" done={done} submit={async data => {
                const photo = data.get('photo') as File
                if (!['image/jpeg', 'image/png'].includes(photo.type) || photo.size > 5 * 1024 * 1024)
                    throw new Error('Choose a JPEG or PNG up to 5 MiB.')
                await api(path + '/photos', 'POST', photo)
            }}>
                <label>Photo file<input type="file" name="photo" required accept="image/jpeg,image/png" /></label>
                <small>JPEG or PNG · 5 MiB maximum · up to 16 megapixels</small>
            </Form> : dialog === 'Triage' ? <Form label="Save triage" done={done} submit={data =>
                api(path + '/triage', 'POST', { version: item.version, category: data.get('category'),
                    priority: data.get('priority'), notes: data.get('notes'), slaTarget: instant(data, 'sla') })}>
                <label>Category<select name="category" required defaultValue=""><option value="">Select category</option>
                    {options(['Mechanical', 'Electrical', 'Controls', 'Safety', 'Quality', 'Other'])}</select></label>
                <label>Priority<select name="priority" required defaultValue=""><option value="">Select priority</option>
                    {options(['Low', 'Medium', 'High', 'Critical'])}</select></label>
                <label>Triage notes<textarea name="notes" required maxLength={2000} rows={4} /></label>
                <label>SLA target<input type="datetime-local" name="sla" required /></label>
                <small>Choose a future deadline in local time.</small>
            </Form> : <Form label="Confirm decision" done={done} submit={data =>
                api(path + '/disposition', 'POST', { version: item.version, reason: data.get('reason'),
                    outcome: dialog === 'Reject' ? 'REJECTED' : 'DUPLICATE', originalCode: data.get('code') })}>
                <p>This decision is permanent.</p>
                {dialog === 'Mark duplicate' && <label>Original incident code<input name="code" required maxLength={64} /></label>}
                <label>Reason<textarea rows={3} name="reason" required maxLength={1000} /></label>
            </Form>}
        </Dialog>}
    </>
}
