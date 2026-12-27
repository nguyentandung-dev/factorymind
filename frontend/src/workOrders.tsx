import { date } from './format'
import { ExecutionPanel, labels, type Execution } from './execution'
import { OrderParts } from './parts'
import { useState } from 'react'
import { ArrowLeft, ChevronLeft, ChevronRight, Plus, RefreshCw, UserPlus } from 'lucide-react'
import { api } from './session'
import { Dialog, Form } from './forms'
import { useData } from './useData'
import './workOrders.css'

type Grant = { role: string; factoryId: string | null }
type Site = { id: string; name: string }
type Machine = Site & { code: string; line: string; status: string }
type Source = {
    id: string; assetId: string; code: string; assetCode: string; assetName: string
    description: string; priority: string | null
}
type Order = {
    id: string; code: string; assetName: string; assetCode: string; incidentCode?: string
    schedule?: { planId: string; day: string }
    title: string; description: string; priority: string; dueAt: string; status: string
    technicianId?: string; technician?: string; version: string
}
type Entry = {
    actor: string; at: string; action: string; reason?: string; previous?: string; technician?: string
}
type Detail = { order: Order; history: Entry[]; execution: Execution }
type Page<T> = { items: T[]; total: number }
const nextStep: Record<string, string> = {
    DRAFT: 'Review the scope and due date before approval.',
    APPROVED: 'Assign a technician to begin work.',
    ASSIGNED: 'The technician can start this order in My Work.',
    IN_PROGRESS: 'Complete required checks and record time and parts before submitting.',
    ON_HOLD: 'Resume work when the hold is resolved.',
    IN_REVIEW: 'A supervisor must verify the work or request rework.',
    REWORK: 'Review the feedback and restart the work.',
    COMPLETED: 'Verify costs and returns before closing the order.',
    CLOSED: 'Work is closed. Review the final costs and history below.',
}
const overdue = (order: Order) => !['COMPLETED', 'CLOSED'].includes(order.status) &&
    Date.parse(order.dueAt) < Date.now()

const actions: Record<string, string> = {
    CREATE: 'Draft created', APPROVE: 'Approved', ASSIGN: 'Assigned', REASSIGN: 'Reassigned',
}

export function WorkOrders({ grants, mine }: { grants: Grant[]; mine: boolean }) {
    const factories = useData<Site[]>('/access/factories')
    const [selected, select] = useState('')
    if (factories.error) return <p role="alert">{factories.error}</p>
    if (!factories.data) return <p>Loading factories…</p>
    const role = mine ? 'Technician' : 'Supervisor'
    const sites = factories.data.filter(f => grants.some(g => g.factoryId === f.id && g.role === role))
    const id = selected || sites[0]?.id
    if (!id) return <p>No active factory grants.</p>
    return <section className="orders">
        <label className="site-choice">Factory<select value={id} onChange={e => select(e.target.value)}>
            {sites.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <OrderList root={'/factories/' + id} key={id} mine={mine} />
    </section>
}

function OrderList({ root, mine }: { root: string; mine: boolean }) {
    const [page, turn] = useState(1)
    const [revision, reload] = useState(0)
    const [adding, add] = useState(false)
    const [id, open] = useState('')
    const refresh = () => reload(r => r + 1)
    const list = useData<Page<Order>>(id ? '' : root + '/work-orders?mine=' + mine + '&size=12&page=' + page, revision)
    if (id) return <OrderDetail root={root} id={id} manage={!mine}
        backLabel={mine ? 'Back to My Work' : 'Back to work orders'} back={() => { open(''); refresh() }} />
    return <>
        <div className="toolbar">
            <h2>{mine ? 'Assigned to me' : 'Corrective orders'}</h2>
            <button aria-label="Refresh orders" onClick={refresh}><RefreshCw /></button>
            {!mine && <button className="primary" onClick={() => add(true)}><Plus />New work order</button>}
        </div>
        {!mine && <p className="order-hint">To link a report, open a triaged incident and choose Create work order.</p>}
        {!list.error && !list.data && <p role="status" className="loading">Loading work orders...</p>}
        {list.error && <p role="alert">{list.error}</p>}
        {list.data && <div className="panel">
            {list.data.items.map(o => <button className="order-row" key={o.id} onClick={() => open(o.id)}>
                <span><strong>{o.title}</strong><small>{o.assetCode} · {o.assetName}</small></span>
                <span>{o.priority}<small className={overdue(o) ? 'late' : ''}>
                    {overdue(o) ? 'Overdue' : 'Due'} {date(o.dueAt)}</small></span>
                <span className={'badge ' + o.status}>{o.status}</span>
                <span>{o.technician || 'Unassigned'}</span>
            </button>)}
            {!list.data.items.length && <p className="empty">{mine ? 'No current assignments.' : 'No work orders yet.'}</p>}
            <footer>{list.data.total} orders · Page {page}<div>
                <button aria-label="Previous page" disabled={page === 1} onClick={() => turn(page - 1)}><ChevronLeft /></button>
                <button aria-label="Next page" disabled={page * 12 >= list.data.total} onClick={() => turn(page + 1)}><ChevronRight /></button>
            </div></footer>
        </div>}
        {adding && <Dialog title="New work order" close={() => add(false)}>
            <CreateOrder root={root} created={value => { add(false); open(value) }} />
        </Dialog>}
    </>
}

export function CreateOrder({ root, source, created }: { root: string; source?: Source; created: (id: string) => void }) {
    const [query, search] = useState('')
    const [page, turn] = useState(1)
    // One key per intentional submission, retained across network and session retries.
    const [key] = useState(() => crypto.randomUUID())
    const machines = useData<Page<Machine>>(source ? '' :
        root + '/assets?size=50&page=' + page + '&q=' + encodeURIComponent(query))
    return <Form label="Create draft" done={() => {}} submit={async data => {
        const result = await api<Order>(root + '/work-orders', 'POST', {
            incidentId: source?.id, assetId: source?.assetId ?? data.get('asset'),
            title: data.get('title'), description: data.get('description'), priority: data.get('priority'),
            dueAt: new Date(String(data.get('due'))).toISOString(),
        }, key)
        created(result.id)
    }}>
        {source ? <div className="order-source"><small>{source.code}</small>
            <strong>{source.assetCode} · {source.assetName}</strong></div> : <>
            <label>Find equipment<input type="search" value={query} maxLength={160}
                onChange={e => { search(e.target.value); turn(1) }} /></label>
            {machines.error && <p role="alert">{machines.error}</p>}
            <label>Asset<select name="asset" required defaultValue="" key={page + ':' + query}>
                <option value="">Select active equipment</option>
                {machines.data?.items.filter(m => m.status !== 'Retired').map(m =>
                    <option key={m.id} value={m.id}>{m.code} · {m.name} · {m.line}</option>)}
            </select></label>
            {machines.data && machines.data.total > 50 && <div className="tools">
                <button type="button" disabled={page === 1} onClick={() => turn(page - 1)}>Previous assets</button>
                <button type="button" disabled={page * 50 >= machines.data.total} onClick={() => turn(page + 1)}>More assets</button>
            </div>}
        </>}
        <label>Title<input name="title" required maxLength={160} /></label>
        <label>Work description<textarea name="description" required maxLength={4000} rows={4}
            defaultValue={source?.description} /></label>
        <label>Priority<select name="priority" required defaultValue={source?.priority || ''}>
            <option value="">Select priority</option>
            {['Low', 'Medium', 'High', 'Critical'].map(p => <option key={p}>{p}</option>)}
        </select></label>
        <label>Due date and time<input type="datetime-local" name="due" required /></label>
        <small>Choose a future deadline in local time. Creating a draft leaves equipment status unchanged.</small>
    </Form>
}

export function OrderDetail({ root, id, manage, back, backLabel }: {
    root: string; id: string; manage: boolean; back: () => void; backLabel: string
}) {
    const [revision, reload] = useState(0)
    const [dialog, show] = useState('')
    const path = root + '/work-orders/' + id
    const { data, error } = useData<Detail>(path, revision)
    const techs = useData<{ id: string; username: string }[]>(
        dialog === 'assign' ? root + '/work-orders/technicians' : '', revision)
    const o = data?.order
    const refresh = () => { show(''); reload(r => r + 1) }
    const assignees = techs.data?.filter(t => t.id !== o?.technicianId)
    async function save(body: object) {
        try {
            await api(path + '/' + dialog, 'POST', body, o?.version + '-' + dialog)
        } catch (err) {
            throw new Error((err as Error).message + ' Close this dialog and refresh to see current details.')
        }
    }
    return <section className="orders">
        <div className="toolbar">
            <button className="link" onClick={back}><ArrowLeft />{backLabel}</button>
            <button aria-label="Refresh order" onClick={refresh}><RefreshCw /></button>
        </div>
        {!error && !data && <p role="status" className="loading">Loading order details...</p>}
        {error && <p role="alert">{error}</p>}
        {o && <>
            <div className="panel incident-card">
                <small>{o.code}</small>
                <div className="toolbar"><h2>{o.title}</h2><span className={'badge ' + o.status}>{o.status}</span></div>
                <p className="incident-description">{o.description}</p>
                {nextStep[o.status] && <p className="next-step">{nextStep[o.status]}</p>}
                <dl className="asset-facts">
                    <div><dt>Asset</dt><dd>{o.assetCode} · {o.assetName}</dd></div>
                    <div><dt>Priority</dt><dd>{o.priority}</dd></div>
                    <div><dt>Due</dt><dd>{date(o.dueAt)}</dd></div>
                    <div><dt>Technician</dt><dd>{o.technician || 'Unassigned'}</dd></div>
                    <div><dt>Source</dt><dd>{o.schedule ? 'Preventive maintenance' : o.incidentCode || 'Standalone'}</dd></div>
                </dl>
                {manage && ['DRAFT', 'APPROVED', 'ASSIGNED'].includes(o.status) && (o.status === 'DRAFT' ?
                    <button className="primary" onClick={() => show('approve')}>Approve order</button> :
                    <button className="primary" onClick={() => show('assign')}><UserPlus />
                        {o.technicianId ? 'Reassign technician' : 'Assign technician'}</button>)}
            </div>
            <ExecutionPanel execution={data.execution} status={o.status} manage={manage} version={o.version}
                path={path} refresh={refresh} />
            <OrderParts key={o.version} root={root} orderId={id} version={o.version} status={o.status} refresh={refresh} />
            <h2>Work order history</h2>
            <ol className="events panel">{data.history.map((entry, index) => <li key={index}>
                <small>{date(entry.at)} · {entry.actor}</small>
                <strong>{actions[entry.action] ?? labels[entry.action.toLowerCase()] ?? entry.action}{actions[entry.action] && entry.technician && ' · '}
                    {entry.previous && entry.previous + ' → '}{actions[entry.action] && entry.technician}</strong>
                {entry.reason && <p>{entry.reason}</p>}
            </li>)}</ol>
            {dialog === 'approve' && <Dialog title="Approve order" close={() => show('')}>
                <Form label="Confirm approval" done={refresh} submit={() => save({ version: o.version })}>
                    <p>Approve {o.title} for assignment?</p>
                </Form>
            </Dialog>}
            {dialog === 'assign' && <Dialog title="Technician assignment" close={() => show('')}>
                <Form label="Save assignment" done={refresh} submit={d => save({
                    version: o.version, technicianId: d.get('technician'), reason: d.get('reason'),
                })}>
                    {techs.error && <p role="alert">{techs.error}</p>}
                    {assignees?.length === 0 && <p>No other eligible technicians in this factory.</p>}
                    <label>Technician<select name="technician" defaultValue="" required>
                        <option value="">Select technician</option>
                        {assignees?.map(t => <option key={t.id} value={t.id}>{t.username}</option>)}
                    </select></label>
                    {o.technicianId && <label>Reassignment reason<input name="reason" required maxLength={1000} /></label>}
                </Form>
            </Dialog>}
        </>}
    </section>
}
