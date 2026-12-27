import { useEffect, useRef, useState } from 'react'
import { Check, ChevronDown, Globe2 } from 'lucide-react'
import { setLocale, t, useLocale } from './locale'

const languages = [['en', 'English'], ['vi', 'Tiếng Việt']] as const
export function Language() {
    const code = useLocale()
    const [open, show] = useState(false)
    const root = useRef<HTMLDivElement>(null)
    const trigger = useRef<HTMLButtonElement>(null)
    function close() {
        show(false)
        trigger.current?.focus()
    }
    useEffect(() => {
        if (!open) return
        root.current?.querySelector<HTMLButtonElement>('[aria-pressed=true]')?.focus()
        function outside(e: PointerEvent) {
            if (!root.current?.contains(e.target as Node)) show(false)
        }
        document.addEventListener('pointerdown', outside)
        return () => document.removeEventListener('pointerdown', outside)
    }, [open])
    return <div className="language" ref={root}
        onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget)) show(false) }}
        onKeyDown={e => {
            if (e.key === 'Escape') close()
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                e.preventDefault()
                if (!open) show(true)
                else {
                    const rows = Array.from(e.currentTarget.querySelectorAll<HTMLButtonElement>('[aria-pressed]'))
                    const i = rows.indexOf(document.activeElement as HTMLButtonElement)
                    rows[(i + (e.key === 'ArrowDown' ? 1 : -1) + rows.length) % rows.length]?.focus()
                }
            }
        }}>
        <button ref={trigger} aria-expanded={open} aria-label={t('Language') + ' · ' + code.toUpperCase()}
            onClick={() => show(!open)}><Globe2 />{code.toUpperCase()}<ChevronDown /></button>
        {open && <div className="languages" role="group" aria-label={t('Language')}>
            <strong>{t('Language')}</strong>
            {languages.map(([id,name]) => <button key={id} lang={id} aria-pressed={code === id}
                onClick={() => { setLocale(id); close() }}>
                <b>{id.toUpperCase()}</b>{name}{code === id && <Check />}
            </button>)}
        </div>}
    </div>
}
