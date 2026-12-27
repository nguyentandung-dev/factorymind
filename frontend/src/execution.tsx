import { date } from './format'
import { useState } from 'react'
import { Dialog, Form } from './forms'
import { api } from './session'

type Totals = { laborSeconds: number; downtimeSeconds: number }
export type Execution = {
    progress: number; summary?: string; outcome?: string; rootCause?: string; canReview: boolean
    checklist: { id: string; label: string; required: boolean; done: boolean }[]
    intervals: { id: string; kind: string; start: string; end: string }[]
    confirmed: Totals; assetConfirmed?: Totals
}

export const labels: Record<string, string> = {
    'add-check': 'Add checklist item', start: 'Start work', check: 'Update checklist',
    hold: 'Put on hold', resume: 'Resume work', progress: 'Update progress', note: 'Add note',
    labor: 'Log labor', downtime: 'Log downtime', 'remove-time': 'Remove entry',
    submit: 'Submit for review', reject: 'Request rework', accept: 'Accept work', close: 'Close order',
}

function Hours({ totals }: { totals: Totals }) {
    return <p>Labor {(totals.laborSeconds / 3600).toFixed(2)} h · Downtime {(totals.downtimeSeconds / 3600).toFixed(2)} h</p>
}

export function ExecutionPanel({ execution: e, status, version, manage, path, refresh }: {
    execution: Execution; status: string; version: string; manage: boolean; path: string; refresh: () => void
}) {
    const [command, set] = useState({ action: '', itemId: '', key: '' })
    const { action, itemId, key } = command
    const active = !manage && status === 'IN_PROGRESS'
    const planning = ['DRAFT', 'APPROVED', 'ASSIGNED'].includes(status)
    const missing = e.checklist.some(c => c.required && !c.done)
    const item = e.checklist.find(c => c.id === itemId)
    const open = (action: string, itemId = '') => set({ action, itemId, key: crypto.randomUUID() })
    const button = (name: string) => <button disabled={name === 'submit' && missing}
        className={['submit', 'start', 'accept', 'close'].includes(name) ? 'primary' : ''}
        onClick={() => open(name)}>{labels[name]}</button>
    async function save(data: FormData) {
        const body: Record<string, unknown> = { version }
        data.forEach((value, field) => {
            if (field === 'start' || field === 'end') body[field] = new Date(String(value)).toISOString()
            else body[field] = field === 'progress' ? Number(value) : value
        })
        if (itemId) body.itemId = itemId
        if (item) body.done = !item.done
        if (action === 'add-check') body.required = data.has('required')
        await api(path + '/' + action, 'POST', body, key)
    }
    return <section className="panel execution">
        <h2>Execution · {e.progress}%</h2>
        <progress aria-label="Work completed" value={e.progress} max={100} />
        <div className="work-tools">
            {manage && planning && button('add-check')}
            {!manage && ['ASSIGNED', 'REWORK'].includes(status) && button('start')}
            {!manage && status === 'ON_HOLD' && button('resume')}
            {active && <>{button('progress')}{button('note')}{button('hold')}</>}
        </div>
        <h3>Checklist</h3>
        {planning && <small>All required checks must be completed before review.</small>}
        {e.checklist.map(c => <button key={c.id} disabled={!active} aria-pressed={c.done}
            onClick={() => open('check', c.id)}>{c.done ? '✓' : '○'} {c.label} · {c.required ? 'Required' : 'Optional'}</button>)}
        {!planning && <>
            <h3>Time entries</h3>
            {!e.intervals.length && <small>No labor or downtime recorded.</small>}
            {e.intervals.map(t => <div className="work-tools" key={t.id}>
                <span>{t.kind} · {date(t.start)} – {date(t.end)}</span>
                {active && <button onClick={() => open('remove-time', t.id)}>Remove entry</button>}
            </div>)}
            {active && <div className="work-tools">{button('labor')}{button('downtime')}</div>}
            <strong>Confirmed on this order</strong><Hours totals={e.confirmed} />
            {e.assetConfirmed && <><strong>Confirmed across this asset</strong><Hours totals={e.assetConfirmed} /></>}
            {e.summary && <p>Submitted work · {e.summary}</p>}
            {e.outcome && <><p>Outcome · {e.outcome}</p><p>Root cause · {e.rootCause}</p></>}
            {active && missing && <small>Complete all required checks before submitting.</small>}
            <div className="work-tools">
                {active && button('submit')}
                {manage && e.canReview && status === 'IN_REVIEW' && <>{button('reject')}{button('accept')}</>}
                {manage && e.canReview && status === 'COMPLETED' && button('close')}
            </div>
        </>}
        {action && <Dialog title={labels[action]} close={() => open('')}>
            <Form label="Confirm" submit={save} done={() => { open(''); refresh() }}>
                {action === 'start' && <p>Begin work and verify the checklist before review.</p>}
                {action === 'add-check' && <>
                    <label>Item<input name="label" required maxLength={160} /></label>
                    <label><input type="checkbox" name="required" defaultChecked /> Required</label>
                </>}
                {item && <p>{item.done ? 'Uncheck' : 'Complete'} {item.label}?</p>}
                {['hold', 'resume', 'reject', 'close', 'remove-time'].includes(action) &&
                    <label>Reason<textarea name="reason" required maxLength={1000} /></label>}
                {action === 'progress' && <label>Progress (%)<input name="progress" type="number" min="0" max="100"
                    defaultValue={e.progress} required /></label>}
                {action === 'note' && <label>Technician note<textarea name="note" required maxLength={2000} /></label>}
                {['labor', 'downtime'].includes(action) && <>
                    <small>Enter local times in the past, up to 24 hours apart. Stored in UTC.</small>
                    <label>Start<input type="datetime-local" name="start" required /></label>
                    <label>End<input type="datetime-local" name="end" required /></label>
                </>}
                {action === 'submit' && <label>Work summary<textarea name="summary" required maxLength={4000} /></label>}
                {action === 'accept' && <>
                    <p>Acceptance confirms all labor and downtime entries.</p>
                    <label>Confirmed outcome<textarea name="outcome" required maxLength={2000} /></label>
                    <label>Root cause<textarea name="rootCause" required maxLength={2000} /></label>
                </>}
            </Form>
        </Dialog>}
    </section>
}
