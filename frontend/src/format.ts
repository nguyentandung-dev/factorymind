// Display instants in the viewer's zone. Calendar keys and UTC report filters stay date-only.
const clock = new Intl.DateTimeFormat(undefined, {
    day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZoneName: 'short',
})
const quantities = new Intl.NumberFormat(undefined, { maximumFractionDigits: 7 })

export const date = (value: string) => clock.format(new Date(value))
export const quantity = (value: number) => quantities.format(value)

// Keep exact decimal strings from the cost ledger out of floating point conversions.
const decimal = quantities.formatToParts(1.5).find(part => part.type === 'decimal')!.value
export const amount = (value: string) => {
    const [integer, fraction] = value.split('.')
    const digits = fraction?.replace(/0+$/, '')
    const whole = integer === '-0' ? quantities.format(-0) : quantities.format(BigInt(integer))
    return whole + (digits ? decimal + digits : '')
}
