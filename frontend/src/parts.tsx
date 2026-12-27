import { date, amount, quantity } from './format'
import { useState } from 'react'
import { ArrowLeft, PackagePlus, RefreshCw } from 'lucide-react'
import { Dialog, Form } from './forms'
import { useData } from './useData'
import { api } from './session'
import './parts.css'

type Grant = { factoryId: string | null; role: string }
type Available = { id: string; code: string; name: string; unit: string; onHand: number }
type Part = Available & { minimum: number; currency: string; unitCost: number; modelIds: string[]; version: string }
type Rate = { actorId: string; at: string; hourlyRate: number; currency: string }
type Model = { id: string; name: string; code: string; kind: string; active: boolean }
type Movement = {
    id: string; partId: string; code: string; unit: string; kind: string; delta: number; balance?: number
    currency?: string; unitCost?: number; orderId?: string; issueId?: string; actorId: string
    at: string; reason: string; returnable?: number; netCost?: string
}
type Labor = {
    entry: { intervalId: string; start: string; end: string; technicianId: string; hourlyRate?: number; currency?: string }
    amount?: string
}
type Costs = {
    labor: Labor[]; unpricedIntervals: number; final: boolean
    totals: { currency: string; parts: string; labor: string; total: string }[]
}
type Materials = { version: string; available: Available[]; movements: Movement[]; costs?: Costs }

export function SpareParts({ grants }: { grants: Grant[] }) {
    const sites = useData<{ id: string; name: string }[]>('/access/factories')
    const [chosen, select] = useState('')
    const choices = sites.data?.filter(s => grants.some(g => g.factoryId === s.id && ['Manager', 'Supervisor'].includes(g.role)))
    const id = chosen || choices?.[0]?.id
    if (sites.error) return <p role="alert">{sites.error}</p>
    if (!id) return <p>{sites.data ? 'No active factories.' : 'Loading factories…'}</p>
    return <section className="stock">
        <label className="site-choice">Factory<select value={id} onChange={e => select(e.target.value)}>
            {choices?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <Catalog key={id} root={'/factories/' + id} manage={grants.some(g => g.factoryId === id && g.role === 'Manager')} />
    </section>
}

function Catalog({ root, manage }: { root: string; manage: boolean }) {
    const [query, search] = useState('')
    const [low, filter] = useState(false)
    const [revision, reload] = useState(0)
    const [selected, select] = useState('')
    const [dialog, show] = useState('')
    const path = root + '/parts'
    const { data, error } = useData<{ parts: Part[]; rates: Rate[] }>(path, revision)
    const models = useData<Model[]>(root + '/assets/catalog', revision)
    const ledger = useData<Movement[]>(selected ? path + '/' + selected + '/movements' : '', revision)
    const refresh = () => { show(''); reload(v => v + 1) }
    const item = data?.parts.find(p => p.id === selected)
    const rows = data?.parts.filter(p => (!low || p.onHand < p.minimum) &&
        (p.code + ' ' + p.name).toLowerCase().includes(query.trim().toLowerCase()))
    const rate = data?.rates[0]
    const close = () => show('')
    return <>
        {!error && !data && <p role="status" className="loading">Loading inventory...</p>}
        {(error || models.error || ledger.error) && <p role="alert">{error || models.error || ledger.error}</p>}
        <div className="stock-tools">
            {selected ? <button onClick={() => select('')}><ArrowLeft />All parts</button> : <h2>Inventory</h2>}
            <button aria-label="Refresh stock" onClick={refresh}><RefreshCw /></button>
            {!selected && <button onClick={() => show('rates')}>Labor rates</button>}
            {manage && !selected && <button className="primary" onClick={() => show('add')}><PackagePlus />New part</button>}
            {manage && item && <>
                <button onClick={() => show('edit')}>Edit part</button>
                <button className="primary" onClick={() => show('adjust')}>Adjust stock</button>
            </>}
        </div>
        {!selected && data && <>
            <div className="stock-metrics">
                <div><small>Catalog</small><strong>{data.parts.length} parts</strong></div>
                <div><small>Below minimum</small><strong>{data.parts.filter(p => p.onHand < p.minimum).length} parts</strong></div>
                <div><small>Labor per hour</small><strong>{rate ? rate.currency + ' ' + quantity(rate.hourlyRate) : 'Not set'}</strong></div>
            </div>
            <div className="stock-tools">
                <input type="search" aria-label="Find a part" placeholder="Search by code or name" value={query}
                    onChange={e => search(e.target.value)} />
                <button aria-pressed={low} onClick={() => filter(!low)}>Below minimum only</button>
            </div>
            <div className="panel">
                {rows?.map(p => <button key={p.id} className="stock-row" onClick={() => select(p.id)}>
                    <span><strong>{p.name}</strong><small>{p.code}</small></span>
                    <span className={p.onHand < p.minimum ? 'stock-low' : ''}>{quantity(p.onHand)} {p.unit}
                        <small>{p.onHand < p.minimum ? 'Below minimum' : 'In range'} · Min {quantity(p.minimum)}</small></span>
                    <span>{p.currency} {quantity(p.unitCost)}<small>Per {p.unit}</small></span>
                    <span>{p.modelIds.length ? p.modelIds.length + ' mapped' : 'All models'}</span>
                </button>)}
                {!rows?.length && <p className="empty">{query || low ? 'No matches. Clear the search or stock filter.' : manage ? 'Add a part to start tracking inventory.' : 'No parts in this factory.'}</p>}
            </div>
        </>}
        {item && <>
            <h2>{item.code} · {item.name}</h2>
            <div className="stock-metrics">
                <div><small>On hand</small><strong>{quantity(item.onHand)} {item.unit}</strong></div>
                <div><small>Minimum</small><strong>{quantity(item.minimum)} {item.unit}</strong></div>
                <div><small>Per {item.unit}</small><strong>{item.currency} {quantity(item.unitCost)}</strong></div>
            </div>
            <p>Compatible models · {item.modelIds.length ? item.modelIds.map(id =>
                models.data?.find(m => m.id === id)?.name ?? id).join(', ') : 'All models'}</p>
            <h3>Movement ledger</h3>
            {!ledger.data && !ledger.error && <p role="status">Loading movements...</p>}
            {ledger.data && <MovementList rows={ledger.data} />}
        </>}
        {(dialog === 'add' || dialog === 'edit') && <Dialog title={item ? 'Edit part' : 'New part'} close={close}>
            <Form label="Save part" done={refresh} submit={form => api(path + (item ? '/' + item.id : ''), item ? 'PUT' : 'POST',
                { ...Object.fromEntries(form), modelIds: form.getAll('modelIds'), version: item?.version })}>
                <label>Part code<input name="code" readOnly={!!item} required maxLength={32} pattern="[a-zA-Z0-9_\-]+" defaultValue={item?.code} /></label>
                <label>Part name<input name="name" required maxLength={160} defaultValue={item?.name} /></label>
                <div className="stock-pair">
                    <label>Unit<input name="unit" required maxLength={16} readOnly={!!item} defaultValue={item?.unit ?? 'each'} /></label>
                    <label>Minimum stock<input type="number" name="minimum" required min="0" step="0.001" max="999999999" defaultValue={item?.minimum ?? 0} /></label>
                </div>
                <Price value={item?.unitCost} currency={item?.currency} />
                <fieldset><legend>Compatible models</legend>
                    <p>No selection allows use on all models.</p>
                    {models.data?.filter(m => m.kind === 'models' && m.active).map(m =>
                        <label key={m.id} className="model-check"><input type="checkbox" name="modelIds" value={m.id}
                            defaultChecked={item?.modelIds.includes(m.id)} />{m.code} · {m.name}</label>)}
                </fieldset>
            </Form>
        </Dialog>}
        {dialog === 'adjust' && item && <Move path={path} part={item} done={refresh} close={close} />}
        {dialog === 'rates' && <Dialog title="Labor rates" close={close}>
            <p>New labor entries use the latest factory rate. Existing entries keep their original rate.</p>
            {manage && <Form label="Set hourly rate" done={refresh}
                submit={form => api(path + '/rates', 'POST', Object.fromEntries(form))}>
                <Price hourly currency={rate?.currency} />
            </Form>}
            {data?.rates.map(r => <article className="stock-line" key={r.at}><strong>{r.currency} {quantity(r.hourlyRate)} / hour</strong>
                <small>{date(r.at)} · {r.actorId}</small></article>)}
        </Dialog>}
    </>
}

function Price({ value, currency, hourly }: { value?: number; currency?: string; hourly?: boolean }) {
    return <div className="stock-pair">
        <label>{hourly ? 'Hourly rate' : 'Unit cost'}<input type="number" min="0" max="999999999" step="0.0001"
            name={hourly ? 'hourlyRate' : 'unitCost'} required defaultValue={value} /></label>
        <label>Currency<input name="currency" required pattern="[A-Za-z]{3}" maxLength={3} placeholder="USD" defaultValue={currency} /></label>
    </div>
}

function MovementList({ rows, returnPart }: { rows: Movement[]; returnPart?: (row: Movement) => void }) {
    return <div className="panel">
        {!rows.length && <p className="empty">No movements yet.</p>}
        {rows.map(m => <article className="stock-line" key={m.id}>
            <strong>{m.kind} · {m.code} · {m.delta > 0 ? '+' : ''}{quantity(m.delta)} {m.unit}</strong>
            <p>{date(m.at)} · {m.reason}</p>
            {m.currency && <p>{m.currency} {m.unitCost} per {m.unit} · Balance {m.balance}</p>}
            {m.netCost != null && <p>Order cost · {m.currency} {amount(m.netCost)}</p>}
            <details><summary>Movement details</summary>
                <small>Movement {m.id}</small><small>Actor {m.actorId}</small>
                {m.orderId && <small>Order {m.orderId}</small>}
                {m.issueId && <small>Original issue {m.issueId}</small>}
            </details>
            {returnPart && !!m.returnable && <button onClick={() => returnPart(m)}>Return parts · {m.returnable} {m.unit} available</button>}
        </article>)}
    </div>
}

function Move({ path, part, orderId, version, issue, available, close, done }: {
    path: string; part?: Part; orderId?: string; version?: string; issue?: Movement; available?: Available[]
    close: () => void; done: () => void
}) {
    const [key] = useState(() => crypto.randomUUID())
    const title = part ? 'Adjust stock' : issue ? 'Return parts' : 'Issue parts'
    return <Dialog title={title} close={close}>
        <Form label={title} done={done} submit={form => {
            const partId = part?.id ?? issue?.partId ?? form.get('partId')
            const quantity = Number(form.get('quantity')) * (form.get('direction') === 'remove' ? -1 : 1)
            return api(path + '/' + partId + '/movements', 'POST', {
                kind: part ? 'ADJUST' : issue ? 'RETURN' : 'ISSUE', quantity, reason: form.get('reason'),
                orderId, issueId: issue?.id, version,
            }, key)
        }}>
            {part && <><p>{part.code} · {quantity(part.onHand)} {part.unit} on hand</p>
                <label>Direction<select name="direction"><option value="add">Add stock</option><option value="remove">Remove stock</option></select></label></>}
            {issue && <p>{issue.code} · Up to {issue.returnable} {issue.unit} from {date(issue.at)}</p>}
            {available && <label>Part<select name="partId" required defaultValue="">
                <option value="">Select compatible stock</option>
                {available.map(p => <option key={p.id} value={p.id}>{p.code} · {p.name} · {quantity(p.onHand)} {p.unit}</option>)}
            </select></label>}
            <label>Quantity<input name="quantity" type="number" required min="0.001" step="0.001" max={issue?.returnable ?? 999999999} /></label>
            <label>Reason<input name="reason" required maxLength={500} /></label>
            <p>For a conflict, refresh stock and the work order before trying again.</p>
        </Form>
    </Dialog>
}

export function OrderParts({ root, orderId, version, status, refresh }: {
    root: string; orderId: string; version: string; status: string; refresh: () => void
}) {
    const path = root + '/parts'
    const { data, error } = useData<Materials>(path + '/orders/' + orderId)
    const [moving, set] = useState<'issue' | Movement>()
    if (error) return <p role="alert">{error}</p>
    if (!data) return <p>Loading parts…</p>
    if (version !== data.version) return <button onClick={refresh}>Refresh changed order</button>
    const running = status === 'IN_PROGRESS'
    const costs = data.costs
    const canReturn = running || (!!costs && status === 'COMPLETED')
    return <section className="stock">
        <div className="stock-tools"><h2>Parts used</h2>
            {running && <button onClick={() => set('issue')} disabled={!data.available.length}>Issue parts</button>}
        </div>
        {running && !data.available.length && <p>No compatible parts in stock. Refresh the order after receiving stock.</p>}
        <MovementList rows={data.movements} returnPart={canReturn ? set : undefined} />
        {costs && <div className="panel stock-costs">
            <h3>{costs.final ? 'Final costs' : 'Maintenance costs'}</h3>
            <p>Confirmed labor and net parts. Currencies are totaled separately.</p>
            {!!costs.unpricedIntervals && <p role="alert">{costs.unpricedIntervals} unpriced labor entries excluded. Totals are partial.</p>}
            {costs.totals.map(t => <div className="stock-metrics" key={t.currency}>
                <div><small>Labor</small><strong>{t.currency} {amount(t.labor)}</strong></div>
                <div><small>Parts</small><strong>{t.currency} {amount(t.parts)}</strong></div>
                <div><small>Total</small><strong>{t.currency} {amount(t.total)}</strong></div>
            </div>)}
            {!costs.totals.length && <p>No priced entries.</p>}
            {costs.labor.length > 0 && <details><summary>Labor breakdown</summary>
                {costs.labor.map(({ entry: e, amount: value }) => <article key={e.intervalId}>
                    <p>{date(e.start)} – {date(e.end)}</p>
                    <p>{value == null ? 'No rate recorded' : e.currency + ' ' + e.hourlyRate + ' / hour · ' + amount(value)}</p>
                    <small>Technician {e.technicianId} · Entry {e.intervalId}</small>
                </article>)}
            </details>}
        </div>}
        {moving && <Move path={path} orderId={orderId} version={version} done={refresh} close={() => set(undefined)}
            issue={moving === 'issue' ? undefined : moving} available={moving === 'issue' ? data.available : undefined} />}
    </section>
}
