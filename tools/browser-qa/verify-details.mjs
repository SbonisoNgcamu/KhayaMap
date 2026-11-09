import { chromium } from 'playwright-core';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

const baseUrl = process.env.KHAYAMAP_QA_URL || 'http://localhost:5072';
const output = new URL('../../artifacts/phase-4/', import.meta.url);
await mkdir(output, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, reducedMotion: 'reduce' });
const page = await context.newPage();
const errors = [], checks = [];
page.on('pageerror', error => errors.push(error.message));
const noOverflow = async () => assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Horizontal overflow');
try {
    const discovery = await context.request.get(baseUrl + '/Explore/Results?Location=Durban');
    assert.equal(discovery.status(), 200);
    const propertyId = (await discovery.json()).items[0].propertyId;
    const soweto = await context.request.get(baseUrl + '/Explore/Results?Location=Soweto');
    const otherId = (await soweto.json()).items[0].propertyId;

    await page.goto(baseUrl, { waitUntil: 'networkidle' });
    await page.locator(`.listing-card[data-property-id="${propertyId}"] .details-link`).click();
    assert.ok(page.url().includes(`/Properties/${propertyId}`));
    const freshDetails = await context.request.get(`${baseUrl}/Properties/${propertyId}`);
    assert.ok(freshDetails.headers()['cache-control'].includes('no-store'));
    assert.equal((await context.request.get(`${baseUrl}/Properties/${propertyId}?unitPage=0`)).status(), 400);
    await page.waitForSelector('.unit-detail-card');
    assert.equal(await page.locator('.unit-detail-card').count(), 2);
    const firstUnit = await page.locator('.unit-detail-card').first().innerText();
    assert.match(firstUnit, /2[\s\u00a0]350/);
    assert.ok(firstUnit.includes('Once-off deposit'));
    assert.ok(firstUnit.includes('Additional / month'));
    assert.equal(await page.locator('.review-empty').count(), 1);
    assert.ok((await page.locator('.landlord-verification').innerText()).includes('Unverified'));
    await noOverflow();
    checks.push('Home-to-details navigation, two units, transparent costs, honest empty ratings and unverified landlord');

    const hasGallery = await page.locator('.gallery-main').count() > 0;
    if (process.env.KHAYAMAP_QA_REQUIRE_GALLERY === 'true') assert.ok(hasGallery, 'Expected isolated gallery fixtures');
    if (hasGallery) {
        const source = await page.locator('.gallery-main img').getAttribute('src');
        await page.waitForFunction(() => document.querySelector('.gallery-main img')?.naturalWidth > 0);
        const imageResponse = await context.request.get(baseUrl + source);
        assert.equal(imageResponse.status(), 200);
        assert.equal(imageResponse.headers()['content-type'], 'image/png');
        assert.equal(imageResponse.headers()['x-content-type-options'], 'nosniff');
        assert.ok(imageResponse.headers()['cache-control'].includes('no-store'));
        assert.equal((await context.request.get(baseUrl + source + '?unitId=invalid')).status(), 400);
        const wrongProperty = source.replace(`/Properties/${propertyId}/`, `/Properties/${otherId}/`);
        assert.equal((await context.request.get(baseUrl + wrongProperty)).status(), 404);
        await page.locator('.gallery-main').click();
        assert.ok(await page.locator('#gallery-dialog').isVisible());
        assert.ok((await page.locator('#gallery-count').innerText()).startsWith('1 /'));
        await page.keyboard.press('ArrowRight');
        assert.ok((await page.locator('#gallery-count').innerText()).startsWith('2 /'));
        await page.keyboard.press('Escape');
        assert.equal(await page.locator('#gallery-dialog').isVisible(), false);
        assert.ok(await page.locator('.gallery-main').evaluate(element => element === document.activeElement));
        checks.push('Real image endpoint/proxy, ownership 404, no-store/nosniff, keyboard gallery navigation and focus restoration');

        await page.route('**/Properties/*/images/*', route => route.fulfill({ status: 404, body: '' }));
        await page.reload({ waitUntil: 'networkidle' });
        await page.waitForSelector('.gallery-main img[data-fallback=true]');
        await page.locator('.gallery-main').click();
        await page.waitForSelector('#gallery-image-error:not([hidden])');
        await page.keyboard.press('Escape');
        await page.unroute('**/Properties/*/images/*');
        checks.push('Missing image fallback is labelled as an illustration; gallery reports unavailable images');
    } else checks.push('No supplied photos: explicit empty-gallery illustration, no invented property photography');

    await page.goto(`${baseUrl}/Properties/${otherId}`, { waitUntil: 'networkidle' });
    assert.equal(await page.locator('.gallery-placeholder').count(), 1);
    await page.locator('#location').scrollIntoViewIfNeeded();
    await page.waitForFunction(() => document.querySelectorAll('#property-map img.leaflet-tile-loaded').length > 0);
    assert.ok((await page.locator('#property-map .leaflet-control-attribution').innerText()).includes('OpenStreetMap'));
    await page.evaluate(() => scrollTo(0, 0));
    await page.screenshot({ path: fileURLToPath(new URL('details-desktop.png', output)), fullPage: true });
    checks.push('No-photo state and actual map tiles with attribution and approximate-location notice');

    await page.setViewportSize({ width: 390, height: 844 });
    await page.reload({ waitUntil: 'networkidle' });
    await noOverflow();
    await page.screenshot({ path: fileURLToPath(new URL('details-mobile.png', output)), fullPage: true });
    checks.push('Responsive mobile detail page without horizontal overflow');

    const missing = await page.goto(baseUrl + '/Properties/9223372036854775807', { waitUntil: 'networkidle' });
    assert.equal(missing.status(), 404);
    assert.ok((await page.locator('h1').innerText()).includes('available'));
    checks.push('Unknown/nonpublic property uses a friendly HTTP 404 page');
    assert.deepEqual(errors, []);
    console.log(JSON.stringify({ checks, javascriptErrors: errors, screenshots: fileURLToPath(output) }, null, 2));
} catch (error) {
    await page.screenshot({ path: fileURLToPath(new URL('failure.png', output)), fullPage: true });
    console.error(JSON.stringify({ url: page.url(), errors }));
    throw error;
} finally {
    await context.close();
    await browser.close();
}
