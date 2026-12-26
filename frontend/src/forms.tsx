import { useState, type FormEvent, type ReactNode } from 'react'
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
        <form onSubmit={send}>
            {children}
            {error && <p role="alert">{error}</p>}
            <button className="primary" disabled={busy}>
                {busy ? 'Working…' : label}
                <ArrowRight size={17} />
            </button>
        </form>
    )
}

export function Dialog({ title, close, children }: { title: string; close: Done; children: ReactNode }) {
    return (
        <dialog
            ref={(d) => {
                if (d && !d.open) d.showModal()
            }}
            onCancel={close}
            aria-label={title}
        >
            <header>
                <h2>{title}</h2>
                <button aria-label="Close" onClick={close}>
                    <X />
                </button>
            </header>
            {children}
        </dialog>
    )
}
