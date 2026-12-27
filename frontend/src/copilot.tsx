import { t } from './locale'
import { Press } from './machine'
import { date } from './format'
import { useEffect, useRef, useState } from 'react'
import { FileText, MessageSquarePlus, Send } from 'lucide-react'
import { Dialog, Form } from './forms'
import { api, citationPdf } from './session'
import { useData } from './useData'
import './copilot.css'

type Site = { id: string; name: string }
type Asset = Site & { code: string }
type Chat = { id: string; asset: string; created: string }
type Index = { mode: string; sessions: Chat[] }
type Source = { chunkId: string; title: string; version: number; page: number; quote: string }
type Message = { id: string; question: string; mode: string; state: string; citations: Source[] }

export function Copilot() {
    const sites = useData<Site[]>('/access/factories')
    const [chosen, select] = useState('')
    const factory = chosen || sites.data?.[0]?.id
    if (sites.error) return <p role="alert">{t(sites.error)}</p>
    if (!factory) return <p>{sites.data ? t("No active factories.") : t("Loading factories…")}</p>
    return <section className="copilot">
        <label className="site-choice">{t("Factory")}<select value={factory} onChange={e => select(e.target.value)}>
            {sites.data?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <Chats key={factory} root={'/factories/' + factory} />
    </section>
}

function Chats({ root }: { root: string }) {
    const [revision, reload] = useState(0)
    const [selected, select] = useState('')
    const [adding, show] = useState(false)
    const path = root + '/chat'
    const { data, error } = useData<Index>(path, revision)
    const current = data?.sessions.find(s => s.id === selected) || data?.sessions[0]
    if (error) return <p role="alert">{t(error)}</p>
    if (!data) return <p>{t("Loading chats…")}</p>
    return <>
        <div className="copilot-bar">
            <strong>{data.mode === 'Offline' ? t("Offline demo · deterministic matching") : t("Local inference")}</strong>
            <button className="primary" onClick={() => show(true)}><MessageSquarePlus />{t("New chat")}</button>
        </div>
        <p>{t("Answers quote approved documents for one asset. Check the cited page before acting.")}</p>
        {current ? <>
            <div className="context illustrated"><Press /><div><small>{t("Equipment in this conversation")}</small><strong>{current.asset}</strong></div></div>
            <label>{t("Conversation")}<select value={current.id} onChange={e => select(e.target.value)}>
                {data.sessions.map(s => <option key={s.id} value={s.id}>
                    {s.asset} · {date(s.created)}
                </option>)}
            </select></label>
            <Thread key={current.id} path={path + '/' + current.id + '/messages'} />
        </> : <p className="empty">{t("Start a chat to look up an asset’s documentation.")}</p>}
        {adding && <NewChat root={root} close={() => show(false)} created={id => {
            select(id)
            reload(n => n + 1)
        }} />}
    </>
}

function NewChat({ root, close, created }: { root: string; close: () => void; created: (id: string) => void }) {
    const [q, search] = useState('')
    const [page, turn] = useState(1)
    const assets = useData<{ items: Asset[]; total: number }>(
        root + '/assets?size=25&page=' + page + '&q=' + encodeURIComponent(q))
    return <Dialog title={t("New chat")} close={close}>
        <Form label={t("Start chat")} done={close} submit={async data => {
            const chat = await api<Chat>(root + '/chat', 'POST', { assetId: data.get('asset') })
            created(chat.id)
        }}>
            <label>{t("Find asset")}<input value={q} onChange={e => { search(e.target.value); turn(1) }} /></label>
            {assets.error && <p role="alert">{t(assets.error)}</p>}
            <label>{t("Asset")}<select required name="asset" key={page + '/' + q}>
                <option value="">{assets.data?.items.length === 0 ? t("No assets found") : t("Choose an asset")}</option>
                {assets.data?.items.map(a => <option key={a.id} value={a.id}>{a.code} · {a.name}</option>)}
            </select></label>
            {assets.data && assets.data.total > 25 && <div className="copilot-bar">
                <button type="button" disabled={page === 1} onClick={() => turn(page - 1)}>{t("Previous")}</button>
                <button type="button" disabled={page * 25 >= assets.data.total} onClick={() => turn(page + 1)}>{t("Next")}</button>
            </div>}
        </Form>
    </Dialog>
}

function Thread({ path }: { path: string }) {
    const [revision, reload] = useState(0)
    const history = useData<Message[]>(path, revision)
    const [question, write] = useState('')
    const [failure, fail] = useState('')
    const [busy, wait] = useState(false)
    const [pdf, open] = useState<{ url: string; title: string; page: number }>()
    const feed = useRef<HTMLDivElement>(null)
    const pending = useRef<AbortController | null>(null)
    useEffect(() => () => pending.current?.abort(), [])
    useEffect(() => () => { if (pdf) URL.revokeObjectURL(pdf.url) }, [pdf])
    useEffect(() => {
        if (feed.current) feed.current.scrollTop = feed.current.scrollHeight
    }, [history.data])

    async function send() {
        if (busy || !question.trim()) return
        const controller = new AbortController()
        pending.current?.abort()
        pending.current = controller
        fail('')
        wait(true)
        try {
            await api<Message>(path, 'POST', { question }, undefined, controller.signal)
            write('')
            reload(n => n + 1)
        } catch (e) {
            if (!controller.signal.aborted) fail((e as Error).message)
        } finally {
            wait(false)
        }
    }
    async function view(id: string, source: Source) {
        fail('')
        const controller = new AbortController()
        pending.current?.abort()
        pending.current = controller
        try {
            const bytes = await citationPdf(path + '/' + id + '/citations/' + source.chunkId, source.page, controller.signal)
            if (!controller.signal.aborted) open({ url: URL.createObjectURL(bytes), page: source.page,
                title: source.title + ' · v' + source.version + ' · Page ' + source.page })
        } catch {
            if (!controller.signal.aborted) {
                fail('This source is unavailable. Check your access and the current document version.')
                reload(n => n + 1)
            }
        }
    }
    return <>
        <div className="chat-feed" ref={feed} role="log" aria-label={t("Latest 50 messages")}>
            {!history.data && !history.error && <p role="status" className="loading">{t("Loading messages...")}</p>}
            {history.data?.length === 0 && <p>{t("Ask a specific question using terms from the document.")}</p>}
            {history.data?.map(m => <article key={m.id}>
                <p className="chat-question">{m.question}</p>
                <small>{m.mode === 'Offline' ? t("Offline demo") : t("Local inference")} {t("· Document excerpts")}</small>
                {m.state === 'Unavailable' && <p>{t("The cited evidence is no longer available.")}</p>}
                {m.state === 'Abstained' && <p>{t("I couldn’t find supporting evidence in approved documents for this asset.")}</p>}
                {m.citations.map(s => <div key={s.chunkId}>
                    <blockquote>{s.quote}</blockquote>
                    <button className="chat-source" disabled={busy} onClick={() => view(m.id, s)}>
                        <FileText />{s.title} · v{s.version} {t("· Page")} {s.page}
                    </button>
                </div>)}
            </article>)}
        </div>
        {(history.error || failure) && <p role="alert">{t(history.error || failure)}</p>}
        <form className="chat-compose" onSubmit={e => { e.preventDefault(); void send() }}>
            <label>{t("Question")}<textarea rows={2} required maxLength={1000} disabled={busy} value={question}
                onChange={e => write(e.target.value)} /></label>
            {busy ? <button type="button" onClick={() => pending.current?.abort()}>{t("Cancel")}</button> :
                <button className="primary" disabled={!question.trim() || !history.data}><Send />{t("Ask")}</button>}
        </form>
        {pdf && <Dialog title={pdf.title} close={() => open(undefined)}>
            <iframe title={pdf.title} src={pdf.url + '#page=' + pdf.page} />
        </Dialog>}
    </>
}
