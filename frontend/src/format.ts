import { locale } from './locale'

const clocks = new Map<string, Intl.DateTimeFormat>()
export function date(value: string) {
    const id = locale()
    if (!clocks.has(id)) clocks.set(id, new Intl.DateTimeFormat(id, {
        day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZoneName: 'short',
    }))
    return clocks.get(id)!.format(new Date(value))
}

export const calendarDay = (value: string) => new Date(value + 'T00:00:00').toLocaleDateString(locale())
export const quantity = (value: number) => value.toLocaleString(locale(), { maximumSignificantDigits: 17 })
export const fixed = (value: number) => value.toLocaleString(locale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })

// Keep ledger decimal strings out of binary floating point.
export function amount(value: string) {
    const format = new Intl.NumberFormat(locale())
    const decimal = format.formatToParts(1.5).find(part => part.type === 'decimal')!.value
    const [integer, fraction] = value.split('.')
    const digits = fraction?.replace(/0+$/, '')
    const whole = format.format(integer === '-0' ? -0 : BigInt(integer))
    return whole + (digits ? decimal + digits : '')
}
