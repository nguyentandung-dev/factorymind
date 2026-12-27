import { date } from './format'
import { useState } from 'react'
import { ClipboardList, FileText, Sparkles } from 'lucide-react'
import { Dialog, Form } from './forms'
import { api } from './session'
import { useData } from './useData'
import './incidentAssistance.css'

type Suggestion = {
    id: string; version: string; category: string; priority: string; evidence: string; decision: string
    generatedAt: string; generatedBy: string; promptVersion: string; reviewedAt?: string; reviewedBy?: string
    finalCategory?: string; finalPriority?: string; reason?: string
}
type Draft = { kind: string; title: string; body: string; priority: string; version: string; promptVersion: string }
type Report = { id: string; title: string; body: string; version: string; confirmedBy: string; confirmedAt: string }
type Review = 'Accepted' | 'Edited' | 'Rejected'
type Props = { path: string; status: string; version: string; refresh: () => void; showOrder: (id: string) => void }
const categories = ['Mechanical', 'Electrical', 'Controls', 'Safety', 'Quality', 'Other']
const priorities = ['Low', 'Medium', 'High', 'Critical']

export function IncidentAssistance({ path, status, version, refresh, showOrder }: Props) {
    const root = path + '/assistance'
    const [revision, update] = useState(0)
    const [draft, preview] = useState<Draft>()
    const [decision, decide] = useState<Review>()
    const [busy, wait] = useState(false)
    const [notice, notify] = useState('')
    const { data, error } = useData<{ suggestions: Suggestion[]; handovers: Report[] }>(root, revision)
    const pending = data?.suggestions.find(s => s.version === version && s.decision === 'Pending')
    const canDraft = status === 'TRIAGED' || status === 'LINKED_TO_WORK_ORDER'
    const order = draft?.kind === 'work-order'
    const close = () => { decide(undefined); preview(undefined) }

    async function generate(kind?: string) {
        wait(true)
        notify('')
        try {
            if (kind) preview(await api<Draft>(root + '/drafts/' + kind, 'POST'))
            else if (await api<{ id: string } | undefined>(root + '/suggestions', 'POST')) update(n => n + 1)
            else notify('Insufficient evidence for a suggestion. Use manual triage.')
        } catch (e) {
            notify((e as Error).message + (status === 'REPORTED' ? ' Manual triage is available.' : ''))
        } finally {
            wait(false)
        }
    }

    async function review(form: FormData) {
        if (!pending || !decision) return
        const proposed = decision === 'Edited'
            ? { category: form.get('category'), priority: form.get('priority') }
            : { category: pending.category, priority: pending.priority }
        if (decision === 'Edited' && proposed.category === pending.category && proposed.priority === pending.priority)
            throw new Error('Change the category or priority, or use Accept suggestion.')
        await api(root + '/suggestions/' + pending.id + '/review', 'POST', {
            decision, version, reason: form.get('reason'),
            ...(decision === 'Rejected' ? {} : { ...proposed, slaTarget: new Date(String(form.get('sla'))).toISOString() }),
        })
    }

    async function confirm(form: FormData) {
        if (!draft) return
        const result = await api<{ id: string }>(root + '/drafts/' + draft.kind + '/confirm', 'POST', {
            confirmed: form.get('confirm') === 'on', version: draft.version, promptVersion: draft.promptVersion,
            ...(order ? { dueAt: new Date(String(form.get('due'))).toISOString() } : {}),
        })
        if (order) showOrder(result.id)
        else update(n => n + 1)
    }

    return <section className="incident-ai" aria-label="Incident assistance">
        <div className="assist-label"><Sparkles size={18} />Copilot · Offline demo</div>
        {status === 'REPORTED' && !pending && <>
            <p>Check the report for a category and priority suggestion. Manual triage is always available.</p>
            <button disabled={busy || !data} onClick={() => generate()}>Suggest triage</button>
        </>}
        {status === 'REPORTED' && pending && <>
            <h3>{pending.category} · {pending.priority}</h3>
            <p>AI suggestion based on “{pending.evidence}” in this report. No triage saved.</p>
            <div className="assist-actions">
                <button onClick={() => decide('Accepted')}>Accept suggestion</button>
                <button onClick={() => decide('Edited')}>Edit suggestion</button>
                <button onClick={() => decide('Rejected')}>Reject suggestion</button>
            </div>
        </>}
        {canDraft && <>
            <p>Preview an AI-generated draft based on confirmed triage. Saving requires your confirmation.</p>
            <div className="assist-actions">
                {!data?.handovers.some(h => h.version === version) &&
                    <button disabled={busy || !data} onClick={() => generate('handover')}><FileText />Draft handover</button>}
                <button disabled={busy || !data} onClick={() => generate('work-order')}><ClipboardList />Draft work order</button>
            </div>
        </>}
        {!data && !error && <p role="status" className="loading">Loading assistance history...</p>}
        {(error || notice) && <p role="alert">{error || notice}</p>}
        {data?.handovers.map(h => <details key={h.id}>
            <summary>Confirmed handover · {date(h.confirmedAt)}</summary>
            <strong>{h.title}</strong><p className="incident-description">{h.body}</p>
            <small>Confirmed by {h.confirmedBy}</small>
        </details>)}
        {!!data?.suggestions.length && <details>
            <summary>Suggestion history ({data.suggestions.length})</summary>
            {data.suggestions.map(s => <article key={s.id}>
                <strong>{s.decision === 'Pending' && s.version !== version ? 'Superseded' : s.decision} · {s.category} · {s.priority}</strong>
                <p>Evidence “{s.evidence}” · {s.promptVersion}</p>
                <small>Requested by {s.generatedBy} · {date(s.generatedAt)}</small>
                {s.reviewedAt && <>
                    {s.finalCategory && <p>Saved triage · {s.finalCategory} · {s.finalPriority}</p>}
                    <p>{s.reason}</p><small>Reviewed by {s.reviewedBy} · {date(s.reviewedAt)}</small>
                </>}
            </article>)}
        </details>}
        {decision && pending && <Dialog title={decision === 'Rejected' ? 'Reject suggestion' : 'Review triage'} close={close}>
            <Form label={decision === 'Rejected' ? 'Confirm rejection' : 'Confirm triage'}
                done={() => { close(); refresh() }} submit={review}>
                <p>Suggested · {pending.category} · {pending.priority}</p>
                {decision === 'Edited' && <>
                    <label>Category<select name="category" defaultValue={pending.category}>
                        {categories.map(v => <option key={v}>{v}</option>)}</select></label>
                    <label>Priority<select name="priority" defaultValue={pending.priority}>
                        {priorities.map(v => <option key={v}>{v}</option>)}</select></label>
                </>}
                {decision !== 'Rejected' && <label>SLA target<input type="datetime-local" name="sla" required /></label>}
                <label>{decision === 'Rejected' ? 'Rejection reason' : 'Triage notes'}
                    <textarea name="reason" required rows={3} maxLength={2000} /></label>
                <small>{decision === 'Rejected' ? 'This leaves the incident open for manual triage.' :
                    'Confirming saves the official classification, priority, notes and SLA.'}</small>
            </Form>
        </Dialog>}
        {draft && <Dialog title={order ? 'AI-generated work-order draft' : 'AI-generated handover draft'} close={close}>
            <Form label={order ? 'Save work-order draft' : 'Save handover'} submit={confirm} done={close}>
                <strong>{draft.title}</strong><p className="incident-description">{draft.body}</p>
                {order && <label>Due date and time<input type="datetime-local" name="due" required /></label>}
                <label className="assist-confirm"><input type="checkbox" name="confirm" required />
                    I reviewed this draft and its source and confirm saving it.</label>
                <small>{order ? 'The order stays unapproved and unassigned.' : 'The report is saved here. No notification is sent.'}</small>
            </Form>
        </Dialog>}
    </section>
}
