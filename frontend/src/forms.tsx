import { t } from './locale'
import { useRef, useLayoutEffect, useState, type FormEvent, type ReactNode } from 'react'
import { ArrowRight, X } from 'lucide-react'

type Done = () => void

export function Form({
    children,
    submit,
    label,
    done,
}: {
    children: ReactNode
    submit: (data: FormData) => Promise<unknown>
    label: string
    done: Done
}) {
    const [error, fail] = useState('')
    const [busy, wait] = useState(false)
    async function send(e: FormEvent<HTMLFormElement>) {
        e.preventDefault()
        const data = new FormData(e.currentTarget)
        wait(true)
        fail('')
        try {
            await submit(data)
            done()
        } catch (e) {
            fail((e as Error).message)
        } finally {
            wait(false)
        }
    }
    return (
        <form aria-busy={busy} onSubmit={send}>
            {children}
            {error && <p role="alert">{t(error)}</p>}
            <button className="primary" disabled={busy}>
                {busy ? t("Working…") : label}
                <ArrowRight size={17} />
            </button>
        </form>
    )
}

export function Dialog({ title, close, children }: { title: string; close: Done; children: ReactNode }) {
    const dialog = useRef<HTMLDialogElement>(null)
    useLayoutEffect(() => {
        const element = dialog.current!
        const trigger = document.activeElement
        element.showModal()
        return () => {
            element.close()
            if (trigger instanceof HTMLElement && trigger.isConnected) trigger.focus()
        }
    }, [])
    return (
        <dialog
            ref={dialog}
            onCancel={close}
            aria-label={title}
        >
            <header>
                <h2>{title}</h2>
                <button aria-label={t("Close")} onClick={close}>
                    <X />
                </button>
            </header>
            {children}
        </dialog>
    )
}

export function FileField({ label, name, accept }: { label: string; name: string; accept: string }) {
    const [filename, setFilename] = useState('')
    return <label>{label}
        <span className="file-field">
            <input aria-label={label} type="file" name={name} required accept={accept}
                onChange={e => setFilename(e.target.files?.[0]?.name ?? '')} />
            <strong aria-hidden="true">{t('Choose file')}</strong>
            <span aria-live="polite">{filename || t('No file selected')}</span>
        </span>
    </label>
}
