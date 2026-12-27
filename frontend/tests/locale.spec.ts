import { test, expect } from '@playwright/test'

test('keyboard language selection survives reload, navigation and sign out', async ({page}) => {
    const button = (name: string) => page.getByRole('button', {name, exact:true})
    await page.goto('/')
    await button('Language · EN').press('Enter')
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('Enter')
    await expect(button('Ngôn ngữ · VI')).toBeFocused()
    await page.reload()
    await button('Đăng nhập').click()
    await expect(page.getByLabel('Tên đăng nhập')).toHaveJSProperty('validationMessage','Vui lòng điền trường này.')
    await page.getByLabel('Tên đăng nhập').fill('PreviewAdmin')
    await page.getByLabel('Mật khẩu').fill(process.env.FM_PREVIEW_PASSWORD!)
    await button('Đăng nhập').click()
    await button('Tổ chức').click()
    await expect(page.locator('h1')).toHaveText('Tổ chức')
    await page.reload()
    await button('Ngôn ngữ · VI').click()
    await page.getByRole('button',{name:/English/}).click()
    await expect(page.locator('h1')).toHaveText('Accounts')
    await button('Language · EN').click()
    await page.getByRole('button',{name:/Tiếng Việt/}).click()
    await button('Đăng xuất').click()
    await expect(button('Đăng nhập')).toBeVisible()
})

test('sign in remains usable without WebGL', async ({page}) => {
    await page.setViewportSize({width:1440,height:900})
    await page.addInitScript(() => {
        const get = HTMLCanvasElement.prototype.getContext
        Object.defineProperty(HTMLCanvasElement.prototype,'getContext',{
            value(this: HTMLCanvasElement,...args: unknown[]) {
                return args[0] === 'webgl2' ? null : Reflect.apply(get,this,args)
            },
        })
    })
    await page.goto('/')
    await expect(page.getByText('Static illustration')).toBeVisible()
    await expect(page.getByLabel('Username')).toBeEditable()
})
