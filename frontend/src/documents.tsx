import { date } from './format'
import { useEffect, useState } from 'react'
import { Download, FileText, Plus } from 'lucide-react'
import { Form, Dialog } from './forms'
import { api, download } from './session'
import { useData } from './useData'
import './documents.css'

type Grant = { factoryId: string | null; role: string }
type Model = { id: string; code: string; name: string; active: boolean; kind: string }
type Revision = {
    id: string; documentId: string; title: string; number: number; state: string
    pages: number; chunkCount: number; modelIds: string[]; sha256: string
    history: { actor: string; at: string; action: string }[]
}
type Chunk = { page: number; ordinal: number; text: string }

export function Documents({ grants }: { grants: Grant[] }) {
    const sites = useData<{ id: string; name: string }[]>('/access/factories')
    const [chosen, select] = useState('')
    const id = chosen || sites.data?.[0]?.id
    if (sites.error) return <p role="alert">{sites.error}</p>
    if (!id) return <p>{sites.data ? 'No active factories.' : 'Loading factories…'}</p>
    const roles = grants.filter(g => g.factoryId === id).map(g => g.role)
    return <section className="library">
        <label className="site-choice">Factory<select value={id} onChange={e => select(e.target.value)}>
            {sites.data?.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <Library key={id} root={'/factories/' + id} manager={roles.includes('Manager')}
            editor={roles.includes('Manager') || roles.includes('Supervisor')} />
    </section>
}

function Library({ root, manager, editor }: { root: string; manager: boolean; editor: boolean }) {
    const [revision, reload] = useState(0)
    const [query, search] = useState('')
    const [dialog, open] = useState('')
    const [selected, select] = useState<Revision>()
    const [failure, fail] = useState('')
    const path = root + '/documents'
    const rows = useData<Revision[]>(path, revision)
    const [poll, tick] = useState(0)
    const status = useData<{ versionId: string; state: string; attempts: number }[]>(path + "/ingestion", revision + poll)
    useEffect(() => {
        if (!status.data?.some(job => ["PENDING", "PROCESSING"].includes(job.state))) return
        const timer = setTimeout(() => tick(n => n + 1), 2500)
        return () => clearTimeout(timer)
    }, [status.data])
    const catalog = useData<Model[]>(root + '/assets/catalog', revision)
    const models = catalog.data?.filter(m => m.kind === 'models') || []
    const chunks = useData<Chunk[]>(dialog === 'Page text' ? path + '/' + selected?.id + '/preview' : '')
    const close = () => open('')
    const done = () => { close(); reload(n => n + 1) }
    const show = (action: string, row?: Revision) => { select(row); open(action); fail('') }
    const error = rows.error || status.error || catalog.error || failure
    const compatible = (v: Revision) => v.modelIds.map(id => {
        const model = models.find(m => m.id === id)
        return model ? model.code + ' · ' + model.name : id
    }).join(', ') || 'All models'
    const visible = rows.data?.filter(v => (v.title + ' ' + compatible(v)).toLowerCase().includes(query.trim().toLowerCase()))
    async function upload(data: FormData) {
        const file = data.get('file') as File
        if (!/\.pdf$/i.test(file.name) || file.type !== 'application/pdf' || file.size > 10485760)
            throw new Error('Choose a PDF up to 10 MiB.')
        const params = new URLSearchParams({ title: String(data.get('title')) })
        if (selected) params.set('documentId', selected.documentId)
        for (const id of data.getAll('model')) params.append('models', String(id))
        await api(path + '?' + params, 'POST', file)
    }

    return <>
        <div className="library-tools">
            <input aria-label="Search documents" placeholder="Search by title or model" value={query}
                onChange={e => search(e.target.value)} />
            {editor && <button className="primary" onClick={() => show('Upload PDF')}><Plus />Upload PDF</button>}
        </div>
        {error && <p role="alert">{error}</p>}
        {!visible && !error && <p className="loading" role="status">Loading documents…</p>}
        {visible?.length === 0 && <p className="empty">{query ? 'No matching documents.' : 'No documents available.'}</p>}
        {visible?.map(v => <article key={v.id}>
            <div className="library-tools">
                <FileText /><h2>{v.title}</h2>
                <strong data-state={v.state}>v{v.number} · {v.state}</strong>
            </div>
            <p>{compatible(v)}</p>
            {v.state === "Approved" && status.data?.filter(job => job.versionId === v.id).map(job =>
                <div key={job.versionId} className="library-tools">
                    <strong role="status" data-state={job.state}>Ingestion · {job.state}</strong>
                    <small>Attempts {job.attempts} / 3</small>
                    {manager && job.state === "FAILED" &&
                        <button onClick={() => show("Retry", v)}>Retry ingestion</button>}
                </div>)}
            <div className="library-tools">
                <button onClick={() => download(path + '/' + v.id + '/file', v.id + '.pdf').catch(e => fail(e.message))}>
                    <Download />Download PDF</button>
                <button onClick={() => show('Page text', v)}>Page text ({v.pages} {v.pages === 1 ? 'page' : 'pages'})</button>
                {editor && v.state === 'Pending' && <button onClick={() => show('Review', v)}>Review</button>}
                {manager && v.state === 'Reviewed' && <button onClick={() => show('Approve', v)}>Approve</button>}
                {manager && ['Pending', 'Reviewed', 'Approved'].includes(v.state) &&
                    <button onClick={() => show('Retire', v)}>Retire</button>}
                {editor && !rows.data?.some(r => r.documentId === v.documentId &&
                    (r.number > v.number || ['Pending', 'Reviewed'].includes(r.state))) &&
                    <button onClick={() => show('New version', v)}>New version</button>}
            </div>
            <details><summary>Version history</summary>
                {v.history.map(h => <p key={h.action}>{h.action} · {date(h.at)} · {h.actor}</p>)}
                <small>SHA-256 · {v.sha256}</small>
            </details>
        </article>)}
        {dialog && <Dialog title={dialog} close={close}>
            {dialog === 'Upload PDF' || dialog === 'New version' ?
                <Form submit={upload} done={done} label="Upload">
                    <label>Title<input name="title" defaultValue={selected?.title} required maxLength={160} /></label>
                    <label>PDF file<input type="file" name="file" required accept="application/pdf" /></label>
                    <small>Text PDFs only · 10 MiB and 250 pages maximum</small>
                    <fieldset><legend>Compatible models · leave empty for all</legend>
                        {models.filter(m => m.active).map(m => <label key={m.id}>
                            <input type="checkbox" name="model" value={m.id}
                                defaultChecked={selected?.modelIds.includes(m.id)} />{m.code} · {m.name}
                        </label>)}
                    </fieldset>
                </Form> : dialog === 'Page text' ?
                    <div>{chunks.error && <p role="alert">{chunks.error}</p>}
                        <p>Untrusted document text · {selected?.chunkCount} chunks</p>
                        {!chunks.data && !chunks.error && <p role="status">Loading pages...</p>}
                        {chunks.data?.map(c => <div key={c.ordinal}><b>Page {c.page} · Chunk {c.ordinal + 1}</b>
                            <p className="page-text">{c.text}</p></div>)}
                    </div> :
                    <Form label="Confirm" done={done}
                        submit={() => api(path + '/' + selected?.id + '/' + dialog.toLowerCase(), 'POST')}>
                        <p>{dialog} {selected?.title} v{selected?.number}?</p>
                        {dialog === 'Approve' && <p>This replaces any current approved version.</p>}
                        {dialog === 'Retire' && <p>Retired versions cannot be republished.</p>}
                    </Form>}
        </Dialog>}
    </>
}
