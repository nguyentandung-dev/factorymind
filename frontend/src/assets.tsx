import { useEffect, useState } from 'react'
import { ArrowLeft, ChevronLeft, ChevronRight, Pencil, Plus, Search, Trash2 } from 'lucide-react'
import { api } from './session'
import { Dialog, Form } from './forms'
import './assets.css'

type Site = { id: string; name: string }
type Unit = Site & { code: string; active: boolean }
type Item = Unit & { kind: string; typeId?: string; manufacturerId?: string }
type Page<T> = { items: T[]; total: number }
type Asset = Site & {
    code: string; serial: string; criticality: string; status: string; version: string
    modelId: string; model: string; type: string; manufacturer: string
    areaId: string; area: string; lineId: string; line: string; metadata: Record<string, string>
}
type Event = {
    actor: string; at: string; from?: string; to: string; reason: string
    fromLocation: string; toLocation: string; fromLineId: string; toLineId: string
}
type Grant = { role: string; factoryId: string | null }
type Done = () => void
const kinds = { types: 'type', manufacturers: 'manufacturer', models: 'model' }
type Kind = keyof typeof kinds
const targets: Record<string, string[]> = {
    Operational: ['Stopped'],
    Stopped: ['Operational', 'Maintenance', 'Retired'],
    Maintenance: ['Operational', 'Stopped', 'Retired'],
    Retired: [],
}
const options = (items: Unit[]) => items.map(i => <option key={i.id} value={i.id}>{i.name} · {i.code}</option>)

async function units(path: string) {
    const items: Unit[] = []
    for (let page = 1; ; page++) {
        const result = await api<Page<Unit>>(path + '?active=true&size=100&page=' + page)
        items.push(...result.items)
        if (!result.items.length || items.length >= result.total) return items
    }
}

function useData<T>(path: string, revision = 0, load: (url: string) => Promise<T> = api<T>): { data?: T; error?: string } {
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

export function Assets({ grants }: { grants: Grant[] }) {
    const sites = useData<Site[]>('/access/factories')
    const [selected, select] = useState('')
    if (sites.error) return <p role="alert">{sites.error}</p>
    if (!sites.data) return <p>Loading factories…</p>
    const site = selected || sites.data[0]?.id
    if (!site) return <p className="empty">No active factory grants.</p>
    const roles = grants.filter(g => g.factoryId === site).map(g => g.role)
    return <section className="assets">
        <label className="site-choice">Factory
            <select value={site} onChange={e => select(e.target.value)}>
                {sites.data.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
            </select>
        </label>
        <Workspace key={site} site={site} manage={roles.includes('Manager')} supervise={roles.includes('Supervisor')} />
    </section>
}

function Workspace({ site, manage, supervise }: { site: string; manage: boolean; supervise: boolean }) {
    const root = '/factories/' + site
    const path = root + '/assets'
    const [revision, reload] = useState(0)
    const [kind, tab] = useState<Kind | ''>('')
    const [query, search] = useState('')
    const [status, filter] = useState('')
    const [page, turn] = useState(1)
    const [id, open] = useState('')
    const [edit, setEdit] = useState<Item | 'new' | 'asset' | 'status'>()
    const [remove, confirm] = useState<Item>()
    const catalog = useData<Item[]>(path + '/catalog', revision)
    const params = new URLSearchParams({ q: query, page: String(page), size: '12' })
    if (status) params.set('status', status)
    const list = useData<Page<Asset>>(!kind && !id ? path + '?' + params : '', revision)
    const detail = useData<Asset>(id ? path + '/' + id : '', revision)
    const history = useData<Event[]>(id ? path + '/' + id + '/history' : '', revision)
    const error = catalog.error || list.error || detail.error || history.error
    const items = catalog.data || []
    const itemName = (key?: string) => items.find(i => i.id === key)?.name
    const matching = items.filter(i => i.kind === kind && (i.code + ' ' + i.name).toLowerCase().includes(query.toLowerCase()))
    const selected = detail.data
    const close = () => { setEdit(undefined); confirm(undefined) }
    const done = () => { close(); reload(r => r + 1) }
    return <>
        {error && <p role="alert">{error}</p>}
        {id ? <>
            <button className="link" onClick={() => open('')}><ArrowLeft />Back to assets</button>
            {selected && <>
                <div className="toolbar">
                    <h2>{selected.name}</h2><Badge status={selected.status} />
                    {manage && selected.status !== 'Retired' &&
                        <button onClick={() => setEdit('asset')}><Pencil />Edit asset</button>}
                    {(manage || supervise) && selected.status !== 'Retired' &&
                        <button className="primary" onClick={() => setEdit('status')}>Change status</button>}
                </div>
                <dl className="panel asset-facts">
                    {Object.entries({ Code: selected.code, Serial: selected.serial, Criticality: selected.criticality,
                        Type: selected.type, Manufacturer: selected.manufacturer, Model: selected.model,
                        Area: selected.area, 'Production line': selected.line }).map(([key, value]) =>
                        <div key={key}><dt>{key}</dt><dd>{value}</dd></div>)}
                    {Object.entries(selected.metadata).map(([k,v]) =>
                        <div key={'meta-' + k}><dt>{k}</dt><dd>{v}</dd></div>)}
                </dl>
                <h2>Asset history</h2>
                <ol className="panel events">{history.data?.map((entry, i) =>
                    <li key={i}>
                        <small>{new Date(entry.at).toLocaleString()} · {entry.actor}</small>
                        <strong>{!entry.from ? entry.to + ' · ' + entry.toLocation :
                            entry.fromLineId !== entry.toLineId ? entry.fromLocation + ' → ' + entry.toLocation :
                            entry.from + ' → ' + entry.to}</strong>
                        <p>{entry.reason}</p>
                    </li>)}</ol>
            </>}
        </> : <>
            <div className="toolbar asset-tabs">
                {(['', 'types', 'manufacturers', 'models'] as const).map(k =>
                    <button key={k} aria-pressed={kind === k} onClick={() => { tab(k); search(''); turn(1); filter('') }}>
                        {k ? k[0].toUpperCase() + k.slice(1) : 'Equipment'}
                    </button>)}
            </div>
            <div className="toolbar">
                <div className="search"><Search /><input aria-label="Search assets" maxLength={160}
                    placeholder={kind ? 'Code or name' : 'Code, name, serial or line'} value={query}
                    onChange={e => { search(e.target.value); turn(1) }} /></div>
                {!kind && <select aria-label="Filter status" value={status} onChange={e => { filter(e.target.value); turn(1) }}>
                    <option value="">All statuses</option>{Object.keys(targets).map(s => <option key={s}>{s}</option>)}
                </select>}
                {manage && <button className="primary" onClick={() => setEdit('new')}><Plus />Add {kind ? kinds[kind] : 'asset'}</button>}
            </div>
            <div className="panel">
                {kind ? matching.map(item => <div className="asset-row" key={item.id}>
                    <div><small>{item.code}</small><strong>{item.name}</strong></div>
                    <p>{item.typeId && itemName(item.typeId) + ' · ' + itemName(item.manufacturerId)}</p>
                    <span className={item.active ? 'badge on' : 'badge'}>{item.active ? 'Active' : 'Inactive'}</span>
                    {manage && <div className="tools">
                        <button aria-label={'Edit ' + item.name} onClick={() => setEdit(item)}><Pencil /></button>
                        {!item.active && <button aria-label={'Delete ' + item.name} onClick={() => confirm(item)}><Trash2 /></button>}
                    </div>}
                </div>) : list.data?.items.map(a =>
                    <button className="asset-row" key={a.id} onClick={() => open(a.id)}>
                        <span><small>{a.code}</small><strong>{a.name}</strong></span>
                        <span>{a.area} / {a.line}<small>{a.manufacturer} · {a.model}</small></span>
                        <Badge status={a.status} /><span>{a.criticality}</span>
                    </button>)}
                {(kind ? catalog.data && !matching.length : list.data && !list.data.items.length) &&
                    <p className="empty">No matching {kind || 'assets'}.</p>}
                {!kind && list.data && <footer>{list.data.total} assets · Page {page}
                    <div><button aria-label="Previous page" disabled={page === 1} onClick={() => turn(page - 1)}><ChevronLeft /></button>
                    <button aria-label="Next page" disabled={page * 12 >= list.data.total} onClick={() => turn(page + 1)}><ChevronRight /></button></div>
                </footer>}
            </div>
        </>}
        {remove && <Dialog title={'Delete ' + remove.name + '?'} close={close}>
            <Form label="Delete" done={done} submit={() => api(path + '/catalog/' + kind + '/' + remove.id, 'DELETE')}>
                <p>Only unreferenced records can be deleted.</p>
            </Form>
        </Dialog>}
        {edit === 'status' && selected && <Dialog title="Change status" close={close}>
            <Form label="Confirm change" done={done} submit={d => api(path + '/' + id + '/status', 'POST',
                { version: selected.version, status: d.get('status'), reason: d.get('reason') })}>
                <p>{selected.name} · {selected.status}</p>
                <label>New status<select name="status" required defaultValue="">
                    <option value="">Select status</option>
                    {targets[selected.status].filter(s => manage || s !== 'Retired').map(s => <option key={s}>{s}</option>)}
                </select></label>
                <label>Reason<input required name="reason" maxLength={500} /></label>
                {manage && selected.status !== 'Operational' && <small>Retirement is permanent.</small>}
            </Form>
        </Dialog>}
        {edit && edit !== 'status' && <Dialog title={(edit === 'new' ? 'Add ' : 'Edit ') + (kind ? kinds[kind] : 'asset')} close={close}>
            {kind ? <CatalogForm path={path + '/catalog/' + kind} kind={kind} items={items}
                item={typeof edit === 'object' ? edit : undefined} done={done} /> :
                <AssetForm root={root} items={items} asset={selected} done={done} />}
        </Dialog>}
    </>
}

function Badge({ status }: { status: string }) {
    return <span className={'badge ' + status}>{status}</span>
}

function Names({ item }: { item?: Site & { code: string } }) {
    return <>
        <label>Code<input name="code" required maxLength={32} defaultValue={item?.code} /></label>
        <label>Name<input name="name" required maxLength={160} defaultValue={item?.name} /></label>
    </>
}

function CatalogForm({ path, kind, items, item, done }: {
    path: string; kind: Kind; items: Item[]; item?: Item; done: Done
}) {
    return <Form label="Save" done={done} submit={d => api(item ? path + '/' + item.id : path, item ? 'PUT' : 'POST',
        { code: d.get('code'), name: d.get('name'), active: d.has('active'),
          typeId: item?.typeId ?? d.get('typeId'), manufacturerId: item?.manufacturerId ?? d.get('manufacturerId') })}>
        <Names item={item} />
        {kind === 'models' && <>
            <label>Type<select required disabled={!!item} name="typeId" defaultValue={item?.typeId || ''}>
                <option value="">Select type</option>{options(items.filter(i => i.kind === 'types' && (i.active || i.id === item?.typeId)))}
            </select></label>
            <label>Manufacturer<select required disabled={!!item} name="manufacturerId" defaultValue={item?.manufacturerId || ''}>
                <option value="">Select manufacturer</option>{options(items.filter(i => i.kind === 'manufacturers' && (i.active || i.id === item?.manufacturerId)))}
            </select></label>
        </>}
        <label className="check"><input name="active" type="checkbox" defaultChecked={item?.active ?? true} />Active</label>
    </Form>
}

function AssetForm({ root, items, asset, done }: { root: string; items: Item[]; asset?: Asset; done: Done }) {
    const [area, setArea] = useState(asset?.areaId || '')
    const [line, setLine] = useState(asset?.lineId || '')
    const [fields, setFields] = useState(Object.entries(asset?.metadata || {}))
    const areas = useData(root + '/areas', 0, units)
    const lines = useData(area ? root + '/areas/' + area + '/production-lines' : '', 0, units)
    const active = new Set(items.filter(i => i.active).map(i => i.id))
    const models = items.filter(i => i.kind === 'models' && i.active && active.has(i.typeId!) && active.has(i.manufacturerId!))
    return <Form label="Save asset" done={done} submit={d => {
        const metadata = Object.fromEntries(fields.map(([key, value]) => [key.trim(), value]))
        if (Object.keys(metadata).length !== fields.length) throw new Error('Use unique metadata names.')
        return api(root + '/assets' + (asset ? '/' + asset.id : ''), asset ? 'PUT' : 'POST',
            { ...Object.fromEntries(d), areaId: area, lineId: line, metadata, version: asset?.version })
    }}>
        <Names item={asset} />
        {!models.length && <small>Add an active type, manufacturer and model first.</small>}
        <label>Model<select name="modelId" required defaultValue={asset?.modelId || ''}>
            <option value="">Select model</option>{options(models)}
        </select></label>
        <label>Serial number<input name="serial" required maxLength={160} defaultValue={asset?.serial} /></label>
        <label>Criticality<select name="criticality" defaultValue={asset?.criticality || 'Medium'}>
            {['Low', 'Medium', 'High', 'Critical'].map(c => <option key={c}>{c}</option>)}
        </select></label>
        {(areas.error || lines.error) && <p role="alert">{areas.error || lines.error}</p>}
        <label>Area<select value={area} required onChange={e => { setArea(e.target.value); setLine('') }}>
            <option value="">Select area</option>{options(areas.data || [])}
        </select></label>
        <label>Production line<select value={line} required onChange={e => setLine(e.target.value)}>
            <option value="">Select line</option>{options(lines.data || [])}
        </select></label>
        {asset && line !== asset.lineId && <label>Move reason<input name="reason" required maxLength={500} /></label>}
        {fields.map((pair, i) => <div className="grant" key={i}>
            {pair.map((v, j) => <label key={j}>{j ? 'Value' : 'Attribute'}
                <input required maxLength={j ? 512 : 64} value={v} onChange={e => {
                    const copy = [...fields]
                    copy[i] = j ? [pair[0], e.target.value] : [e.target.value, pair[1]]
                    setFields(copy)
                }} />
            </label>)}
            <button type="button" aria-label="Remove attribute" onClick={() => setFields(fields.filter((_, k) => k !== i))}><Trash2 /></button>
        </div>)}
        <button type="button" disabled={fields.length >= 32} onClick={() => setFields([...fields, ['', '']])}><Plus />Add attribute</button>
    </Form>
}
