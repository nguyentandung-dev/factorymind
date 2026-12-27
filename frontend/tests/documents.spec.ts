import { expect, test } from '@playwright/test'
import { incidentFixture } from './incidentFixture'

function manual() {
    const text = 'BT /F1 12 Tf 10 150 Td (<b>Sample limits</b>) Tj ET'
    const objects = [
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
        `<< /Length ${text.length} >>\nstream\n${text}\nendstream`,
    ]
    let pdf = '%PDF-1.4\n'
    let refs = 'xref\n0 6\n0000000000 65535 f \n'
    objects.forEach((obj, i) => {
        refs += String(pdf.length).padStart(10, '0') + ' 00000 n \n'
        pdf += `${i + 1} 0 obj\n${obj}\nendobj\n`
    })
    return Buffer.from(pdf + refs + 'trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n' + pdf.length + '\n%%EOF')
}

test('review, publish, read and retire a factory PDF on mobile', async ({ page }) => {
    test.setTimeout(90000)
    const { tag, secret } = await incidentFixture(page)
    const button = (name: string) => page.getByRole('button', { name, exact: true })
    async function login(role: string) {
        await page.getByLabel('Username').fill(role + tag)
        await page.getByLabel('Password').fill(secret)
        await button('Sign in').click()
        await button('Documents').click()
    }
    const fits = async () => expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth &&
        [...document.querySelectorAll('dialog')].every(d => d.scrollWidth <= d.clientWidth))).toBe(true)
    await page.setViewportSize({ width: 390, height: 844 })
    await login('Supervisor')
    await button('Upload PDF').click()
    await page.getByLabel('Title', { exact: true }).fill('Press guide')
    await page.getByLabel('PDF file').setInputFiles({ name: 'press.pdf', mimeType: 'application/pdf', buffer: manual() })
    await page.getByRole('checkbox', { name: /P600/ }).check()
    await fits()
    await button('Upload').click()
    await page.getByRole('button', { name: /Page text/ }).click()
    await expect(page.getByText('<b>Sample limits</b>', { exact: true })).toBeVisible()
    await button('Close').click()
    await button('Review').click()
    await button('Confirm').click()
    await expect(page.getByText('v1 · Reviewed')).toBeVisible()
    await expect(button('Approve')).toHaveCount(0)
    await fits()
    await button('Sign out').click()
    await login('Manager')
    await button('Approve').click()
    await button('Confirm').click()
    await expect(page.getByText('v1 · Approved')).toBeVisible()
    await button('Sign out').click()
    await login('Technician')
    await expect(page.getByRole('status').filter({ hasText: 'READY' })).toBeVisible({ timeout: 20000 })
    await expect(button('Upload PDF')).toHaveCount(0)
    const download = page.waitForEvent('download')
    await button('Download PDF').click()
    expect((await download).suggestedFilename()).toMatch(/\.pdf$/)
    await button('Copilot').click()
    await expect(page.getByText(/Offline demo .* deterministic matching/)).toBeVisible()
    await button('New chat').click()
    await page.getByRole('combobox', { name: 'Asset', exact: true }).selectOption({ label: 'PR-1 · Press 1' })
    await button('Start chat').click()
    await page.getByLabel('Question').fill('Sample limits')
    await button('Ask').click()
    await expect(page.getByRole('log').getByText('<b>Sample limits</b>', { exact: true })).toBeVisible()
    await fits()
    await button('Press guide · v1 · Page 1').click()
    await expect(page.locator('dialog iframe')).toHaveAttribute('src', /^blob:.*#page=1$/)
    await fits()
    await button('Close').click()
    await page.getByLabel('Question').fill('Missing spindle torque')
    await button('Ask').click()
    await expect(page.getByText(/find supporting evidence/)).toBeVisible()
    await fits()
    await button('Sign out').click()
    await login('Manager')
    await button('Retire').click()
    await button('Confirm').click()
    await expect(page.getByText('v1 · Retired')).toBeVisible()
    await button('Sign out').click()
    await page.setViewportSize({ width: 1280, height: 850 })
    await login('Technician')
    await button('Copilot').click()
    await expect(page.getByText('The cited evidence is no longer available.')).toBeVisible()
    await expect(button('Press guide · v1 · Page 1')).toHaveCount(0)
    await fits()
})
