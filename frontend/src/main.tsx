import { t, useLocale, validate } from './locale'
import { Language } from './Language'
import { Simulation } from './Simulation'
import { useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import {
    Bell, ChartColumn, History,
    MessageSquare,
    BookOpen,
    Boxes,
    ClipboardList,
    ClipboardCheck,
    CalendarDays,
    Package,
    Wrench,
    Building2,
    ChevronLeft,
    ChevronRight,
    Layers3,
    LogOut,
    Pencil,
    Plus,
    Search,
    ShieldCheck,
    Trash2,
    UserRound,
    Users,
    X,
} from 'lucide-react'
import { api, login, logout } from './session'
import { Dialog, Form } from './forms'
import { Assets } from './assets'
import { Incidents } from './incidents'
import { WorkOrders } from './workOrders'
import { Maintenance } from './maintenance'
import { SpareParts } from './parts'
import { Copilot } from './copilot'
import { Documents } from './documents'
import './style.css'
import './workspace.css'
import { Dashboard, Activity } from './reporting'
import './industrial.css'

type Grant = { role: string; factoryId: string | null }
type Account = {
    id: string
    username: string
    email: string | null
    displayName: string | null
    access: Grant[]
    disabled: boolean
}
type Unit = { id: string; name: string; code: string; active: boolean }
type Page<T> = { items: T[]; total: number }
type Done = () => void
const roles = ['Admin', 'Manager', 'Supervisor', 'Technician', 'Operator']
const initials = (name: string) =>
    name
        .split(' ')
        .map((s) => s[0])
        .join('')
        .slice(0, 2)
        .toUpperCase()
const field = (data: FormData, key: string) => String(data.get(key) ?? '').trim()

function Brand() {
    return (
        <div className="brand">
            <span>
                <svg viewBox="0 0 32 32" width="30" aria-hidden="true" fill="currentColor">
                    <path d="M3 6h26l-4 5H10v4h12l-4 5h-8v6H3zm11 20 12-13v13h-5v-3l-3 3z"/>
                </svg>
            </span>
            FactoryMind
        </div>
    )
}

function Login({ open }: { open: Done }) {
    return (
        <div className="login">
            <section className="intro">
                <Brand />
                <div className="mast">
                    <small>{t("Industrial maintenance")}</small>
                    <h1>Factory<span>Mind</span></h1>
                </div>
                <Simulation />
            </section>
            <main>
                <Language />
                <div className="signin">
                    <Brand />
                    <small className="folio">{t("Workspace access")}</small><h2>{t("Welcome back")}</h2>
                    <p>{t("Sign in with your internal account.")}</p>
                    <Form
                        label={t("Sign in")}
                        submit={(d) => login(field(d, 'username'), String(d.get('password')))}
                        done={open}
                    >
                        <label>
                            {t("Username")}
                            <input
                                required
                                autoComplete="username"
                                name="username"
                                placeholder={t("Enter your username")}
                            />
                        </label>
                        <label>
                            {t("Password")}
                            <input
                                required
                                autoComplete="current-password"
                                type="password"
                                name="password"
                                placeholder={t("Enter your password")}
                            />
                        </label>
                    </Form>
                    <div className="note">
                        <ShieldCheck size={17} />
                        {t("Access is managed by your administrator.")}
                    </div>
                </div>
            </main>
        </div>
    )
}

function ProfileFields({ me }: { me?: Account }) {
    return (
        <>
            <label>
                {t("Display name")}
                <input
                    name="displayName"
                    required
                    maxLength={100}
                    defaultValue={me?.displayName || me?.username}
                />
            </label>
            <label>
                {t("Email")}
                <input name="email" required type="email" maxLength={256} defaultValue={me?.email || ''} />
            </label>
        </>
    )
}

function Profile({ me, refresh }: { me: Account; refresh: Done }) {
    const [saved, save] = useState(false)
    return (
        <section className="panel profile">
            <div className="person">
                <b className="avatar">{initials(me.displayName || me.username)}</b>
                <div>
                    <strong>{me.username}</strong>
                    <p>{[...new Set(me.access.map((a) => t(a.role)))].join(', ')}</p>
                </div>
            </div>
            <Form
                label={t("Save profile")}
                done={() => {
                    save(true)
                    refresh()
                }}
                submit={(d) => api('/me', 'PUT', Object.fromEntries(d))}
            >
                <ProfileFields me={me} />
            </Form>
            {saved && <p role="status">{t("Profile saved.")}</p>}
        </section>
    )
}

function AccountForm({ user, sites, done }: { user?: Account; sites: Unit[]; done: Done }) {
    const [access, set] = useState<Grant[]>(user?.access ?? [{ role: 'Operator', factoryId: null }])
    const change = (i: number, g: Grant) => set(access.map((a, j) => (j === i ? g : a)))
    return (
        <Form
            label={user ? t("Save access") : t("Create account")}
            done={done}
            submit={(d) =>
                user
                    ? api('/users/' + user.id + '/access', 'PUT', access)
                    : api('/users', 'POST', {
                          username: field(d, 'username'),
                          password: d.get('password'),
                          access,
                          profile: { displayName: field(d, 'displayName'), email: field(d, 'email') },
                      })
            }
        >
            {!user && (
                <>
                    <label>
                        {t("Username")}
                        <input required name="username" autoComplete="off" />
                    </label>
                    <ProfileFields />
                    <label>
                        {t("Initial password")}
                        <input
                            name="password"
                            type="password"
                            autoComplete="new-password"
                            required
                            minLength={14}
                            maxLength={256}
                        />
                        <small>{t("14+ characters with upper and lower case, a digit and a symbol.")}</small>
                    </label>
                </>
            )}
            {user && <p>{t("Changing access signs")} {user.username} {t("out of all sessions.")}</p>}
            {access.map((a, i) => (
                <div className="grant" key={i}>
                    <label>
                        {t("Role")}
                        <select
                            value={a.role}
                            onChange={(e) =>
                                change(i, {
                                    role: e.target.value,
                                    factoryId: e.target.value === 'Admin' ? null : a.factoryId,
                                })
                            }
                        >
                            {roles.map((r) => (
                                <option key={r} value={r}>{t(r)}</option>
                            ))}
                        </select>
                    </label>
                    {a.role !== 'Admin' && (
                        <label>
                            {t("Factory")}
                            <select
                                required
                                value={a.factoryId || ''}
                                onChange={(e) => change(i, { ...a, factoryId: e.target.value })}
                            >
                                <option value="">{t("Select factory")}</option>
                                {sites.map((s) => (
                                    <option key={s.id} value={s.id} disabled={!s.active}>
                                        {s.name}
                                    </option>
                                ))}
                            </select>
                        </label>
                    )}
                    {access.length > 1 && (
                        <button
                            type="button"
                            aria-label={t("Remove grant")}
                            onClick={() => set(access.filter((_, j) => j !== i))}
                        >
                            <X />
                        </button>
                    )}
                </div>
            ))}
            <button type="button" onClick={() => set([...access, { role: 'Operator', factoryId: null }])}>
                <Plus />
                {t("Add grant")}
            </button>
        </Form>
    )
}

function UnitForm({ unit, done, path }: { unit?: Unit; done: Done; path: string }) {
    return (
        <Form
            label={unit ? t("Save changes") : t("Create")}
            done={done}
            submit={(d) =>
                api(path + (unit ? '/' + unit.id : ''), unit ? 'PUT' : 'POST', {
                    name: field(d, 'name'),
                    code: field(d, 'code'),
                    active: d.has('active'),
                })
            }
        >
            <label>
                {t("Name")}
                <input required name="name" maxLength={160} defaultValue={unit?.name} />
            </label>
            <label>
                {t("Code")}
                <input
                    required
                    name="code"
                    pattern="[A-Za-z0-9_\-]+"
                    maxLength={32}
                    defaultValue={unit?.code}
                />
            </label>
            <label className="check">
                <input type="checkbox" name="active" defaultChecked={unit?.active ?? true} />
                {t("Active")}
            </label>
            <small>
                {t("Inactive locations and their children are hidden from operational users. Only inactive, unreferenced locations can be deleted.")}
            </small>
        </Form>
    )
}

async function allSites() {
    const sites: Unit[] = []
    for (let page = 1; ; page++) {
        const next = await api<Page<Unit>>('/factories?size=100&page=' + page)
        sites.push(...next.items)
        if (!next.items.length || sites.length >= next.total) return sites
    }
}

function Directory({ people, me, admin }: { people: boolean; me: Account; admin: boolean }) {
    const [trail, move] = useState<Unit[]>([])
    const [company, setCompany] = useState<Unit>()
    const [page, setPage] = useState(1)
    const [filter, setFilter] = useState('')
    const [q, search] = useState('')
    const [data, load] = useState<Page<Account | Unit>>()
    const [sites, setSites] = useState<Unit[]>([])
    const [error, fail] = useState('')
    const [revision, update] = useState(0)
    const [editor, edit] = useState<{ kind: string; row?: Account | Unit }>()
    const level = trail.length
    const noun = people ? 'account' : ['factory', 'area', 'production line'][level]
    const path = people
        ? '/users'
        : '/factories' +
          (level ? '/' + trail[0].id + '/areas' : '') +
          (level === 2 ? '/' + trail[1].id + '/production-lines' : '')
    const reset = () => {
        setPage(1)
        search('')
        setFilter('')
    }
    const done = () => {
        edit(undefined)
        update(revision + 1)
    }
    const row = editor?.row
    useEffect(() => {
        let active = true
        load(undefined)
        fail('')
        const url =
            path +
            '?size=8&page=' +
            page +
            '&q=' +
            encodeURIComponent(q) +
            (filter ? '&active=' + filter : '')
        Promise.all([
            api<Page<Account | Unit>>(url),
            people ? allSites() : Promise.resolve([]),
            people ? undefined : api<Page<Unit>>('/company'),
        ])
            .then(([result, factories, root]) => {
                if (!active) return
                if (page > 1 && result.items.length === 0) {
                    setPage(page - 1)
                    return
                }
                load(result)
                setSites(factories)
                setCompany(root?.items[0])
            })
            .catch((e) => {
                if (active) fail(e.message)
            })
        return () => {
            active = false
        }
    }, [path, people, page, q, filter, revision])
    return (
        <>
            {!people && (
                <div className="crumb">
                    <Building2 />
                    <button
                        onClick={() => {
                            move([])
                            reset()
                        }}
                    >
                        {company?.name || t("Company")}
                    </button>
                    {admin && company && (
                        <button
                            aria-label={t("Edit company")}
                            onClick={() => edit({ kind: 'Edit company', row: company })}
                        >
                            <Pencil />
                        </button>
                    )}
                    {trail.map((u, i) => (
                        <span key={u.id}>
                            <ChevronRight />
                            <button
                                onClick={() => {
                                    move(trail.slice(0, i + 1))
                                    reset()
                                }}
                            >
                                {u.name}
                            </button>
                        </span>
                    ))}
                </div>
            )}
            <div className="toolbar">
                <label className="search">
                    <Search />
                    <input
                        aria-label={t("Search")}
                        placeholder={people ? t("Search name, username or email") : t("Search name or code")}
                        value={q}
                        onChange={(e) => {
                            search(e.target.value)
                            setPage(1)
                        }}
                    />
                </label>
                {!people && admin && (
                    <select
                        aria-label={t("Filter status")}
                        value={filter}
                        onChange={(e) => {
                            setFilter(e.target.value)
                            setPage(1)
                        }}
                    >
                        <option value="">{t("All statuses")}</option>
                        <option value="true">{t("Active")}</option>
                        <option value="false">{t("Inactive")}</option>
                    </select>
                )}
                {admin && (
                    <button className="primary" onClick={() => edit({ kind: 'Add ' + noun })}>
                        <Plus />
                        {t("Add")} {t(noun)}
                    </button>
                )}
            </div>
            <section className="panel list">
                <div className="row heading">
                    <span>{people ? t("Account") : t(noun)}</span>
                    <span>{people ? t("Access") : t("Code")}</span>
                    <span>{t("Status")}</span>
                    <span />
                </div>
                {error ? (
                    <p role="alert">{t(error)}</p>
                ) : !data ? (
                    <p role="status" className="loading">{t("Loading…")}</p>
                ) : !data.total ? (
                    <p className="empty">{t("No matching records.")}</p>
                ) : (
                    data.items.map((r) => {
                        const user = 'username' in r
                        const enabled = user ? !r.disabled : r.active
                        const name = user ? r.displayName || r.username : r.name
                        const canEdit = admin && (!user || (r.id !== me.id && enabled))
                        return (
                            <div key={r.id} className="row">
                                <div className="person">
                                    <b className="avatar">{user ? initials(name) : <Layers3 />}</b>
                                    <div>
                                        {!user && level < 2 ? (
                                            <button
                                                className="link"
                                                onClick={() => {
                                                    move([...trail, r])
                                                    reset()
                                                }}
                                            >
                                                {name}
                                                <ChevronRight />
                                            </button>
                                        ) : (
                                            <strong>{name}</strong>
                                        )}
                                        {user && (
                                            <small>
                                                {r.username}
                                                {r.email ? ' · ' + r.email : ''}
                                            </small>
                                        )}
                                    </div>
                                </div>
                                <div className="details">
                                    {user
                                        ? r.access.map((a) => (
                                              <div key={a.role + a.factoryId}>
                                                  {t(a.role)}
                                                  {a.factoryId
                                                      ? ' · ' +
                                                        (sites.find((s) => s.id === a.factoryId)?.name ||
                                                            t("Unavailable"))
                                                      : ''}
                                              </div>
                                          ))
                                        : r.code}
                                </div>
                                <div>
                                    <span className={'badge ' + (enabled ? 'on' : '')}>
                                        {enabled ? t("Active") : user ? t("Disabled") : t("Inactive")}
                                    </span>
                                </div>
                                <div className="tools">
                                    {canEdit && (
                                        <>
                                            <button
                                                aria-label={t("Edit") + ' ' + name}
                                                onClick={() =>
                                                    edit({
                                                        kind: user ? 'Edit access' : 'Edit ' + noun,
                                                        row: r,
                                                    })
                                                }
                                            >
                                                <Pencil />
                                            </button>
                                            {(user || !enabled) && (
                                                <button
                                                    className="danger"
                                                    aria-label={(user ? t("Disable") + ' ' : t("Delete") + ' ') + name}
                                                    onClick={() =>
                                                        edit({
                                                            kind: user
                                                                ? 'Disable account'
                                                                : 'Delete ' + noun,
                                                            row: r,
                                                        })
                                                    }
                                                >
                                                    {user ? <ShieldCheck /> : <Trash2 />}
                                                </button>
                                            )}
                                        </>
                                    )}
                                </div>
                            </div>
                        )
                    })
                )}
                <footer>
                    {data?.total ?? 0} {t("total")}{' '}
                    <div>
                        <button
                            aria-label={t("Previous")}
                            disabled={page === 1}
                            onClick={() => setPage(page - 1)}
                        >
                            <ChevronLeft />
                        </button>
                        {t("Page")} {page}{' '}
                        <button
                            aria-label={t("Next")}
                            disabled={!data || page * 8 >= data.total}
                            onClick={() => setPage(page + 1)}
                        >
                            <ChevronRight />
                        </button>
                    </div>
                </footer>
            </section>
            {editor && (
                <Dialog title={t(editor.kind)} close={() => edit(undefined)}>
                    {row && /^(Disable|Delete)/.test(editor.kind) ? (
                        <Form
                            label={t(editor.kind)}
                            done={done}
                            submit={() =>
                                api(
                                    path + '/' + row.id + (people ? '/disable' : ''),
                                    people ? 'POST' : 'DELETE',
                                )
                            }
                        >
                            <p>
                                {t("Confirm this action for")}{' '}
                                <strong>{'username' in row ? row.username : row.name}</strong>.{' '}
                                {people ? t("All sessions will end immediately.") : t("This cannot be undone.")}
                            </p>
                        </Form>
                    ) : people ? (
                        <AccountForm user={row as Account | undefined} sites={sites} done={done} />
                    ) : (
                        <UnitForm
                            path={editor.kind === 'Edit company' ? '/company' : path}
                            unit={row as Unit | undefined}
                            done={done}
                        />
                    )}
                </Dialog>
            )}
        </>
    )
}

function App() {
    useLocale()
    const [me, setMe] = useState<Account | null>()
    const [tab, select] = useState('')
    const [error, fail] = useState('')
    const refresh = () =>
        api<Account>('/me')
            .then(setMe)
            .catch(() => setMe(null))
    useEffect(() => {
        const clear = () => {
            setMe(null)
            select('')
            fail('')
        }
        window.addEventListener('signed-out', clear)
        refresh()
        return () => window.removeEventListener('signed-out', clear)
    }, [])
    useEffect(() => {
        if (tab) document.getElementById('workspace-title')?.focus()
    }, [tab])
    if (me === undefined) return <p className="empty">{t("Opening FactoryMind…")}</p>
    if (!me) return <Login open={refresh} />
    const admin = me.access.some((a) => a.role === 'Admin')
    const active = tab || (admin ? 'Accounts' : 'My profile')
    const incidentGrants = me.access.filter(g => g.factoryId && ['Operator', 'Supervisor'].includes(g.role))
    const supervisor = me.access.some(g => g.factoryId && g.role === 'Supervisor')
    const technician = me.access.some(g => g.factoryId && g.role === 'Technician')
    const managed = me.access.filter(g => g.role === 'Manager' && g.factoryId).map(g => g.factoryId!)
    const links = [
        ...(managed.length ? [{ name: 'Dashboard', Icon: ChartColumn }] : []),
        ...(admin ? [{ name: 'Audit history', Icon: History }] : []),
        ...(me.access.some(g => g.factoryId) ? [{ name: 'Notifications', Icon: Bell }] : []),
        ...(admin ? [{ name: 'Accounts', Icon: Users }] : []),
        ...(me.access.some(g => g.factoryId) ? [{ name: 'Assets', Icon: Boxes }] : []),
        ...(incidentGrants.length ? [{ name: 'Incidents', Icon: ClipboardList }] : []),
        ...(supervisor ? [{ name: 'Work orders', Icon: ClipboardCheck }] : []),
        ...(supervisor ? [{ name: 'Maintenance', Icon: CalendarDays }] : []),
        ...(supervisor || me.access.some(g => g.factoryId && g.role === 'Manager') ? [{ name: 'Spare parts', Icon: Package }] : []),
        ...(me.access.some(g => g.factoryId) ? [{ name: 'Documents', Icon: BookOpen }, { name: 'Copilot', Icon: MessageSquare }] : []),
        ...(technician ? [{ name: 'My Work', Icon: Wrench }] : []),
        { name: 'Organization', Icon: Building2 },
        { name: 'My profile', Icon: UserRound },
    ]
    return (
        <div className="shell">
            <a className="skip-link" href="#workspace">{t("Skip to content")}</a>
            <aside>
                <Brand />
                <nav aria-label={t("Workspace")}>
                    {links.map(({ name, Icon }) => (
                        <button
                            key={name}
                            aria-current={name === active ? 'page' : undefined}
                            onClick={() => select(name)}
                        >
                            <Icon />
                            {t(name)}
                        </button>
                    ))}
                </nav>
                <button className="logout" onClick={() => logout().catch((e) => fail(e.message))}>
                    <LogOut />
                    {t("Sign out")}
                </button>
            </aside>
            <main id="workspace" tabIndex={-1}>
                <header>
                    <div>
                        <small>{admin ? t("ADMINISTRATION") : t("WORKSPACE")}</small>
                        <h1 id="workspace-title" tabIndex={-1}>{t(active)}</h1>
                    </div>
                    <button className="person" onClick={() => select('My profile')}>
                        <b className="avatar">{initials(me.displayName || me.username)}</b>
                        {me.displayName || me.username}
                    </button>
                    <Language />
                </header>
                {error && <p role="alert">{t(error)}</p>}
                {active === 'Dashboard' ? <Dashboard managed={managed} />
                : active === 'Notifications' || active === 'Audit history' ?
                    <Activity key={active} audit={active === 'Audit history'} />
                : active === 'Copilot' ? (
                    <Copilot />
                ) : active === 'Documents' ? (
                    <Documents grants={me.access} />
                ) : active === 'Spare parts' ? (
                    <SpareParts grants={me.access} />
                ) : active === 'Maintenance' ? (
                    <Maintenance grants={me.access} />
                ) : active === 'Work orders' || active === 'My Work' ? (
                    <WorkOrders key={active} grants={me.access} mine={active === 'My Work'} />
                ) : active === 'Incidents' ? (
                    <Incidents grants={incidentGrants} actor={me.id} />
                ) : active === 'Assets' ? (
                    <Assets grants={me.access} />
                ) : active === 'My profile' ? (
                    <Profile me={me} refresh={refresh} />
                ) : (
                    <Directory key={active} people={active === 'Accounts'} admin={admin} me={me} />
                )}
            </main>
        </div>
    )
}
for (const event of ['invalid', 'input', 'change']) {
    document.addEventListener(event, ({ target }) => {
        if (target instanceof HTMLInputElement || target instanceof HTMLSelectElement || target instanceof HTMLTextAreaElement)
            validate(target)
    }, true)
}
createRoot(document.getElementById('root')!).render(<App />)
