import { useSyncExternalStore } from 'react'
import { vi } from './vi'

export type Locale = 'en' | 'vi'
const key = 'factorymind.locale'
let current: Locale = 'en'
try { if (localStorage.getItem(key) === 'vi') current = 'vi' } catch { /* session only */ }
const listeners = new Set<() => void>()
function updateDocument() {
    document.documentElement.lang = current
    document.title = `FactoryMind · ${t('Workspace')}`
}
export const locale = () => current
export function setLocale(next: Locale) {
    current = next
    updateDocument()
    try { localStorage.setItem(key, next) } catch { /* private browsing */ }
    listeners.forEach(update => update())
}
updateDocument()
function subscribe(update: () => void) {
    listeners.add(update)
    return () => { listeners.delete(update) }
}
export const useLocale = () => useSyncExternalStore(subscribe, locale)

// Only call for UI copy and declared enums. Never translate record content.
export function t(key?: string | null): string {
    if (!key) return ''
    return current === 'vi' && Object.hasOwn(vi, key) ? vi[key] : key
}

type Field = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement
export function validate(field: Field) {
    field.setCustomValidity('')
    const state = field.validity
    if (state.valid) return
    const issue = state.valueMissing ? field.type === 'checkbox' ? 'Please check this field.'
        : field instanceof HTMLSelectElement ? 'Please select an option.' : 'Please fill out this field.'
        : state.rangeUnderflow || state.rangeOverflow ? 'Value outside the allowed range.'
        : state.typeMismatch && field.type === 'email' ? 'Enter a valid email address.' : 'Enter a valid value.'
    field.setCustomValidity(t(issue))
}
