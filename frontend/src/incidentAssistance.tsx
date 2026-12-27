import { t } from './locale'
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

    return <section className="incident-ai" aria-label={t("Incident assistance")}>
        <div className="assist-label"><Sparkles size={18} />{t("Copilot · Offline demo")}</div>
        {status === 'REPORTED' && !pending && <>
            <p>{t("Check the report for a category and priority suggestion. Manual triage is always available.")}</p>
            <button disabled={busy || !data} onClick={() => generate()}>{t("Suggest triage")}</button>
        </>}
        {status === 'REPORTED' && pending && <>
            <h3>{t(pending.category)} · {t(pending.priority)}</h3>
            <p>{t("AI suggestion based on “")}{pending.evidence}{t("” in this report. No triage saved.")}</p>
            <div className="assist-actions">
                <button onClick={() => decide('Accepted')}>{t("Accept suggestion")}</button>
                <button onClick={() => decide('Edited')}>{t("Edit suggestion")}</button>
                <button onClick={() => decide('Rejected')}>{t("Reject suggestion")}</button>
            </div>
        </>}
        {canDraft && <>
            <p>{t("Preview an AI-generated draft based on confirmed triage. Saving requires your confirmation.")}</p>
            <div className="assist-actions">
                {!data?.handovers.some(h => h.version === version) &&
                    <button disabled={busy || !data} onClick={() => generate('handover')}><FileText />{t("Draft handover")}</button>}
                <button disabled={busy || !data} onClick={() => generate('work-order')}><ClipboardList />{t("Draft work order")}</button>
            </div>
        </>}
        {!data && !error && <p role="status" className="loading">{t("Loading assistance history...")}</p>}
        {(error || notice) && <p role="alert">{t(error || notice)}</p>}
        {data?.handovers.map(h => <details key={h.id}>
            <summary>{t("Confirmed handover ·")} {date(h.confirmedAt)}</summary>
            <strong>{h.title}</strong><p className="incident-description">{h.body}</p>
            <small>{t("Confirmed by")} {h.confirmedBy}</small>
        </details>)}
        {!!data?.suggestions.length && <details>
            <summary>{t("Suggestion history (")}{data.suggestions.length})</summary>
            {data.suggestions.map(s => <article key={s.id}>
                <strong>{s.decision === 'Pending' && s.version !== version ? t("Superseded") : t(s.decision)} · {t(s.category)} · {t(s.priority)}</strong>
                <p>{t("Evidence “")}{s.evidence}” · {s.promptVersion}</p>
                <small>{t("Requested by")} {s.generatedBy} · {date(s.generatedAt)}</small>
                {s.reviewedAt && <>
                    {s.finalCategory && <p>{t("Saved triage ·")} {t(s.finalCategory)} · {t(s.finalPriority)}</p>}
                    <p>{s.reason}</p><small>{t("Reviewed by")} {s.reviewedBy} · {date(s.reviewedAt)}</small>
                </>}
            </article>)}
        </details>}
        {decision && pending && <Dialog title={decision === 'Rejected' ? t("Reject suggestion") : t("Review triage")} close={close}>
            <Form label={decision === 'Rejected' ? t("Confirm rejection") : t("Confirm triage")}
                done={() => { close(); refresh() }} submit={review}>
                <p>{t("Suggested ·")} {t(pending.category)} · {t(pending.priority)}</p>
                {decision === 'Edited' && <>
                    <label>{t("Category")}<select name="category" defaultValue={pending.category}>
                        {categories.map(v => <option key={v} value={v}>{t(v)}</option>)}</select></label>
                    <label>{t("Priority")}<select name="priority" defaultValue={pending.priority}>
                        {priorities.map(v => <option key={v} value={v}>{t(v)}</option>)}</select></label>
                </>}
                {decision !== 'Rejected' && <label>{t("SLA target")}<input type="datetime-local" name="sla" required /></label>}
                <label>{decision === 'Rejected' ? t("Rejection reason") : t("Triage notes")}
                    <textarea name="reason" required rows={3} maxLength={2000} /></label>
                <small>{decision === 'Rejected' ? t("This leaves the incident open for manual triage.") :
                    t("Confirming saves the official classification, priority, notes and SLA.")}</small>
            </Form>
        </Dialog>}
        {draft && <Dialog title={order ? t("AI-generated work-order draft") : t("AI-generated handover draft")} close={close}>
            <Form label={order ? t("Save work-order draft") : t("Save handover")} submit={confirm} done={close}>
                <strong>{draft.title}</strong><p className="incident-description">{draft.body}</p>
                {order && <label>{t("Due date and time")}<input type="datetime-local" name="due" required /></label>}
                <label className="assist-confirm"><input type="checkbox" name="confirm" required />
                    {t("I reviewed this draft and its source and confirm saving it.")}</label>
                <small>{order ? t("The order stays unapproved and unassigned.") : t("The report is saved here. No notification is sent.")}</small>
            </Form>
        </Dialog>}
    </section>
}
