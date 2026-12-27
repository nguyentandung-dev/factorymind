import { calendarDay } from './format'
import { t, locale } from './locale'
import { Press } from './machine'
import { date } from './format'
import { useState } from 'react'
import { CalendarDays, List, Plus, RefreshCw } from 'lucide-react'
import { Dialog, Form } from './forms'
import { api } from './session'
import { useData } from './useData'
import { OrderDetail } from './workOrders'
import './maintenance.css'

type Settings = {
    assetId: string; title: string; start: string; frequency: string; interval: number; timeZone: string
    dueDays: number; checklist: string[]; active: boolean; version: string
}
type Plan = { id: string; asset: string; settings: Settings; next: string; attempts: number; failed: boolean }
type Entry = {
    planId: string; title: string; asset: string; day: string; timeZone: string; dueAt: string
    orderId?: string; status: string; indicator: string
}
type Revision = { actor: string; at: string; settings: Settings }
type Machine = { id: string; code: string; name: string; status: string }
const today = () => new Date().toLocaleDateString('sv-SE')
const recurrence = (s: Settings) => locale() === 'vi'
    ? 'Mỗi ' + s.interval + ' ' + ({ Daily: 'ngày', Weekly: 'tuần', Monthly: 'tháng' }[s.frequency])
    : 'Every ' + s.interval + ' ' +
    ({ Daily: 'day', Weekly: 'week', Monthly: 'month' }[s.frequency]) + (s.interval === 1 ? '' : 's')

export function Maintenance({ grants }: { grants: { factoryId: string | null; role: string }[] }) {
    const sites = useData<{ id: string; name: string }[]>('/access/factories')
    const [factory, select] = useState('')
    const choices = sites.data?.filter(site => grants.some(g => g.role === 'Supervisor' && g.factoryId === site.id))
    const id = factory || choices?.[0]?.id
    if (sites.error) return <p role="alert">{t(sites.error)}</p>
    if (!id) return <p>{sites.data ? t("No active factories.") : t("Loading factories…")}</p>
    return <section className="orders pm">
        <label className="site-choice">{t("Factory")}<select value={id} onChange={e => select(e.target.value)}>
            {choices?.map(site => <option value={site.id} key={site.id}>{site.name}</option>)}
        </select></label>
        <Planner key={id} root={'/factories/' + id} />
    </section>
}

function Planner({ root }: { root: string }) {
    const [month, setMonth] = useState(today().slice(0, 7))
    const [asset, filter] = useState('')
    const [grid, calendar] = useState(false)
    const [version, reload] = useState(0)
    const [editing, edit] = useState<Plan | 'new'>()
    const [history, show] = useState<Plan>()
    const [order, open] = useState<string>()
    const path = root + '/maintenance'
    const { data, error } = useData<{ plans: Plan[]; entries: Entry[] }>(month ? path + '?month=' + month + '-01' : '', version)
    const revisions = useData<Revision[]>(history ? path + '/' + history.id + '/history' : '', version)
    const plans = data?.plans.filter(p => !asset || p.settings.assetId === asset) ?? []
    const ids = new Set(plans.map(p => p.id))
    const entries = data?.entries.filter(e => ids.has(e.planId)) ?? []
    const options = new Map(data?.plans.map(p => [p.settings.assetId, p.asset]))
    const refresh = () => reload(v => v + 1)
    const first = new Date(month + '-01T00:00:00')
    const days = new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate()
    if (order) return <OrderDetail root={root} id={order} manage backLabel="Back to schedule"
        back={() => { open(undefined); refresh() }} />
    function row(e: Entry) {
        const deadline = new Date(e.dueAt).toLocaleString(locale(), {
            timeZone: e.timeZone, day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit',
        })
        return <button className={'pm-entry ' + e.indicator} key={e.planId + e.day}
            onClick={() => e.orderId ? open(e.orderId) : edit(plans.find(p => p.id === e.planId))}>
            {!grid && <time>{calendarDay(e.day)}</time>}
            <span><strong>{e.title}</strong><small>{e.asset}</small></span>
            <span>{t("Due")} {deadline}<small>{e.timeZone}</small></span>
            <span>{t(e.status)}<small>{t(e.indicator)}</small></span>
        </button>
    }
    return <>
        <div className="pm-filters">
            <label>{t("Schedule month")}<input type="month" min="2000-01" max="2250-12" value={month}
                onChange={e => setMonth(e.target.value)} /></label>
            <label>{t("Equipment")}<select value={asset} onChange={e => filter(e.target.value)}>
                <option value="">{t("All plan assets")}</option>
                {Array.from(options, ([id, name]) => <option key={id} value={id}>{name}</option>)}
            </select></label>
            <button aria-label={t("Refresh schedule")} onClick={refresh}><RefreshCw /></button>
            <button className="primary" onClick={() => edit('new')}><Plus />{t("New plan")}</button>
        </div>
        {month && !data && !error && <p role="status" className="loading">{t("Loading schedule...")}</p>}
        {error && <p role="alert">{t(error)}</p>}
        {!month && <p>{t("Select a month to see scheduled maintenance.")}</p>}
        {data && <>
            <div className="pm-heading"><h2>{t("Schedule")}</h2>
                <button aria-pressed={!grid} onClick={() => calendar(false)}><List />{t("List")}</button>
                <button aria-pressed={grid} onClick={() => calendar(true)}><CalendarDays />{t("Calendar")}</button>
            </div>
            <p>{entries.length} {t("scheduled ·")} {entries.filter(e => e.indicator === 'Overdue').length} {t("overdue · Dates in plan time zones")}</p>
            {!entries.length && <p className="empty">{t("No maintenance scheduled this month.")}</p>}
            {grid ? <div className="pm-calendar">
                {Array.from({ length: days }, (_, i) => {
                    const day = month + '-' + String(i + 1).padStart(2, '0')
                    const items = entries.filter(e => e.day === day)
                    return <div key={day} className={items.length ? 'occupied' : 'vacant'}
                        style={i === 0 ? { gridColumnStart: (first.getDay() + 6) % 7 + 1 } : undefined}>
                        <b>{new Date(day + 'T00:00:00').toLocaleDateString(locale(), { weekday: 'short', day: 'numeric' })}</b>
                        {items.map(row)}
                    </div>
                })}
            </div> : <div className="panel">{entries.map(row)}</div>}
            <h2>{t("Maintenance plans")}</h2>
            {!plans.length && <p>{t("Create a plan to schedule inspections for this factory.")}</p>}
            {plans.map(p => <div className="panel pm-plan" key={p.id}>
                <div className="illustrated"><Press /><div><strong>{p.settings.title}</strong><small>{p.asset} · {recurrence(p.settings)}</small></div></div>
                <div>{!p.settings.active ? t("Paused") : p.failed ? t("Retry limit reached") : t("Active")}
                    {p.settings.active && <small>{t("Next")} {calendarDay(p.next)} · {p.settings.timeZone}</small>}</div>
                <button onClick={() => edit(p)}>{t("Edit plan")}</button>
                <button onClick={() => show(p)}>{t("History")}</button>
            </div>)}
        </>}
        {editing && <PlanEditor root={root} plan={editing === 'new' ? undefined : editing}
            close={() => edit(undefined)} saved={() => { edit(undefined); filter(''); refresh() }} />}
        {history && <Dialog title={t("Plan history")} close={() => show(undefined)}>
            {revisions.error && <p role="alert">{t(revisions.error)}</p>}
            {revisions.data?.map(({ actor, at, settings: s }) => <article className="pm-revision" key={s.version}>
                <strong>{s.title} · {s.active ? t("Active") : t("Paused")}</strong>
                <p>{actor} · {date(at)}</p>
                <p>{recurrence(s)} {t("from")} {calendarDay(s.start)} · {s.timeZone} {t("· Due +")}{s.dueDays} {t("days")}</p>
                <ul>{s.checklist.map(c => <li key={c}>{c}</li>)}</ul>
            </article>)}
        </Dialog>}
    </>
}

function PlanEditor({ root, plan, close, saved }: { root: string; plan?: Plan; close: () => void; saved: () => void }) {
    const [q, search] = useState('')
    const [page, turn] = useState(1)
    const assets = useData<{ items: Machine[]; total: number }>(plan ? '' :
        root + '/assets?size=50&page=' + page + '&q=' + encodeURIComponent(q))
    const s = plan?.settings
    return <Dialog title={plan ? t("Edit plan") : t("New maintenance plan")} close={close}>
        <Form label={plan ? t("Save changes") : t("Create plan")} done={saved} submit={async data => {
            const active = data.get('state') === 'Active'
            data.delete('state')
            const input = {
                ...Object.fromEntries(data), assetId: s?.assetId ?? data.get('assetId'), version: s?.version,
                active, interval: Number(data.get('interval')), dueDays: Number(data.get('dueDays')),
                checklist: String(data.get('checklist')).split('\n').map(v => v.trim()).filter(Boolean),
            }
            await api(root + '/maintenance' + (plan ? '/' + plan.id : ''), plan ? 'PUT' : 'POST', input)
        }}>
            {plan ? <p>{plan.asset}</p> : <>
                <label>{t("Find equipment")}<input type="search" value={q} onChange={e => { search(e.target.value); turn(1) }} /></label>
                {assets.error && <p role="alert">{t(assets.error)}</p>}
                <label>{t("Asset")}<select name="assetId" key={q + page} defaultValue="" required>
                    <option value="">{t("Choose equipment")}</option>
                    {assets.data?.items.filter(a => a.status !== 'Retired').map(a =>
                        <option key={a.id} value={a.id}>{a.code} · {a.name}</option>)}
                </select></label>
                {assets.data && assets.data.total > 50 && <div className="toolbar">
                    <button type="button" disabled={page === 1} onClick={() => turn(page - 1)}>{t("Previous")}</button>
                    <button type="button" disabled={page * 50 >= assets.data.total} onClick={() => turn(page + 1)}>{t("Next")}</button>
                </div>}
            </>}
            <label>{t("Plan name")}<input name="title" required maxLength={160} defaultValue={s?.title} /></label>
            <label>{t("Plan state")}<select name="state" defaultValue={s?.active === false ? 'Paused' : 'Active'}>
                <option value="Active">{t("Active")}</option><option value="Paused">{t("Paused")}</option>
            </select></label>
            <div className="pm-pair">
                <label>{t("Repeat every")}<input type="number" name="interval" min="1" max="365" required defaultValue={s?.interval ?? 1} /></label>
                <label>{t("Frequency")}<select name="frequency" defaultValue={s?.frequency ?? 'Monthly'}>
                    <option value="Daily">{t("Daily")}</option><option value="Weekly">{t("Weekly")}</option><option value="Monthly">{t("Monthly")}</option>
                </select></label>
            </div>
            <label>{t("Start date")}<input type="date" required min="2000-01-01" max="2200-12-31" name="start" defaultValue={s?.start ?? today()} /></label>
            <label>{t("Time zone")}<input name="timeZone" list="zones" required defaultValue={s?.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone} /></label>
            <datalist id="zones"><option>UTC</option>{Intl.supportedValuesOf('timeZone').map(z => <option key={z}>{z}</option>)}</datalist>
            <label>{t("Days until due")}<input name="dueDays" type="number" required min="0" max="365" defaultValue={s?.dueDays ?? 0} /></label>
            <p>{t("Due at the end of the local day. Zero means the scheduled day. Past starts generate missed work.")}</p>
            <label>{t("Required checklist (one item per line)")}<textarea name="checklist" rows={4} required defaultValue={s?.checklist.join('\n')} /></label>
        </Form>
    </Dialog>
}
