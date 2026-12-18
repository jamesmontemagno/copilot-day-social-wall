import assert from 'node:assert/strict'
import fs from 'node:fs/promises'
import path from 'node:path'
import { chromium } from 'playwright-core'

const origin = process.env.EVENTWALL_SUBMISSION_URL ?? 'http://127.0.0.1:5082'
const browser = await chromium.launch({ channel: process.env.BROWSER_CHANNEL ?? 'msedge', headless: true })
try {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, colorScheme: 'dark' })
  await context.addInitScript(() => localStorage.setItem('eventwall:theme', 'dark'))
  const page = await context.newPage()
  const errors = []
  page.on('pageerror', error => errors.push(error.message))
  const posts = []
  // Exercise the real Blazor form without adding rehearsal questions to any database.
  await page.route('**/api/public/submissions', route => {
    posts.push(route.request().postDataJSON())
    return route.fulfill({ status: 202, json: { received: true } })
  })
  await page.goto(origin)
  await page.getByLabel('Your question', { exact: true }).waitFor()
  await page.evaluate(() => document.fonts.ready)
  assert.equal(await page.locator('html').getAttribute('data-event-theme'), 'copilotday', 'Set Event__Theme=copilotday on Submission')
  assert.equal(await page.locator('html[data-theme="light"][data-color-mode="light"]').count(), 1)
  assert.equal(await page.getByRole('button', { name: 'Light theme' }).count(), 0)
  assert.equal(await page.evaluate(() => getComputedStyle(document.documentElement).colorScheme), 'light only')
  assert.equal(await page.evaluate(() => localStorage.getItem('eventwall:theme')), 'dark')
  const divider = page.locator('question-divider')
  await page.waitForFunction(() => document.querySelector('question-divider')?.dataset.motionActive === 'true')
  await page.waitForFunction(() => document.querySelector('question-divider')?.style.getPropertyValue('--reveal-front') === '2000')
  await page.getByRole('button', { name: 'Pause pulse' }).focus()
  await page.keyboard.press('Enter')
  assert.equal(await divider.getAttribute('data-pulse-paused'), 'true')
  assert.equal(await page.locator('.question-tile-pulse').first().evaluate(element => getComputedStyle(element).animationPlayState), 'paused')
  await page.getByRole('button', { name: 'Resume pulse' }).click()
  assert.equal(await divider.getAttribute('data-pulse-paused'), 'false')
  assert.equal(await page.locator('.question-tile-pulse').first().evaluate(element => getComputedStyle(element).animationPlayState), 'running')

  await page.setViewportSize({ width: 390, height: 844 })
  await page.locator('.question-header').scrollIntoViewIfNeeded()
  await page.waitForFunction(() => document.querySelector('question-divider')?.dataset.motionActive === 'false')
  await divider.scrollIntoViewIfNeeded()
  await page.waitForFunction(() => document.querySelector('question-divider')?.dataset.motionActive === 'true')

  await page.emulateMedia({ reducedMotion: 'reduce' })
  await page.getByRole('button', { name: 'Pause pulse' }).waitFor({ state: 'hidden' })
  assert.equal(await page.locator('.question-duck').evaluate(element => element.getAnimations().length), 0)
  assert.equal(await page.locator('.question-tile-pulse').first().evaluate(element => element.getAnimations().length), 0)

  await page.getByLabel('Your question', { exact: true }).fill('How can our team use Copilot responsibly?')
  await page.getByLabel('Name (optional)', { exact: true }).fill('Design rehearsal')
  await page.getByRole('button', { name: 'Submit question', exact: true }).click()
  await page.getByRole('heading', { name: 'Safely in the queue', exact: true }).waitFor()
  await page.waitForFunction(() => document.activeElement?.classList.contains('question-success'))
  assert.equal(posts.length, 1)
  assert.equal(posts[0].text, 'How can our team use Copilot responsibly?')
  await page.getByRole('button', { name: 'Submit next question', exact: true }).click()
  await page.waitForFunction(() => document.activeElement?.id === 'question-text')
  assert.equal(await page.getByLabel('Your question', { exact: true }).inputValue(), '')
  assert.deepEqual(errors, [])
  await context.close()

  for (const width of [1440, 1024, 768, 390, 340]) {
    const responsive = await browser.newContext({
      viewport: { width, height: width === 1440 ? 1000 : 844 },
      reducedMotion: 'reduce',
    })
    const site = await responsive.newPage()
    await site.goto(origin)
    await site.getByLabel('Your question', { exact: true }).waitFor()
    await site.evaluate(() => document.fonts.ready)
    assert.ok(await site.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `No overflow at ${width}px`)
    assert.ok((await site.locator('textarea').boundingBox()).height >= 208)
    if (width <= 640 && await site.locator('.question-mobile-navigation').count()) {
      await site.locator('.question-mobile-navigation summary').click()
      assert.ok(await site.locator('.question-mobile-navigation .question-event-link').isVisible())
      assert.match(await site.locator('.question-mobile-navigation a').getAttribute('href'), /^https:\/\//)
      await site.locator('.question-mobile-navigation summary').click()
    }
    await site.getByLabel('Your question', { exact: true }).fill('Contrast rehearsal')
    const contrast = await site.locator('.question-card .question-send').evaluate(element => {
      const luminance = value => {
        const channels = value.match(/[\d.]+/g).slice(0, 3).map(Number).map(channel => {
          const c = channel / 255
          return c <= .04045 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4
        })
        return channels.reduce((sum, channel, index) => sum + channel * [.2126, .7152, .0722][index], 0)
      }
      const style = getComputedStyle(element)
      const [ink, background] = [style.color, style.backgroundColor].map(luminance)
      return (Math.max(ink, background) + .05) / (Math.min(ink, background) + .05)
    })
    assert.ok(contrast >= 4.5, `Submit text contrast ${contrast.toFixed(2)} is at least 4.5:1`)
    await site.getByLabel('Your question', { exact: true }).fill('')
    await site.getByLabel('Your question', { exact: true }).blur()
    if (process.env.DEMO_OUTPUT && [1440, 390].includes(width)) {
      await fs.mkdir(process.env.DEMO_OUTPUT, { recursive: true })
      await site.screenshot({ path: path.join(process.env.DEMO_OUTPUT, `questions-after-${width}.png`), fullPage: true })
    }
    await responsive.close()
  }
  console.log('PASS: real Blazor confirmation and focus, protected payload, responsive 1440/1024/768/390/340px layouts, mobile event navigation, 4.5:1 submit contrast, pulse pause/resume, and reduced motion. POST receipts were intercepted; no questions were stored.')
} finally {
  await browser.close()
}
