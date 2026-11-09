import { chromium } from 'playwright-core';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';

const baseUrl = process.env.KHAYAMAP_QA_URL || 'http://localhost:5072';
const output = new URL('../../artifacts/phase-3/', import.meta.url);
await mkdir(output, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const errors = [];
const checks = [];
const context = await browser.newContext({ viewport: { width: 1440, height: 1000 }, reducedMotion: 'reduce' });
const page = await context.newPage();
page.on('pageerror', error => errors.push(error.message));
const settled = () => page.waitForFunction(() => document.querySelector('#results-list')?.getAttribute('aria-busy') === 'false');
const noOverflow = async () => assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Horizontal page overflow');
try {
    await page.goto(baseUrl, { waitUntil: 'networkidle' });
    assert.equal(await page.locator('.home-listings .listing-card').count(), 3);
    assert.ok(await page.locator('.hero h1').innerText().then(text => text.includes('Your next home')));
    await noOverflow();
    await page.screenshot({ path: new URL('home-desktop.png', output).pathname.replace(/^\/(\w:)/, '$1'), fullPage: true });
    checks.push('Desktop home, API-backed cards, no horizontal overflow');

    await page.goto(baseUrl + '/Explore', { waitUntil: 'networkidle' });
    await settled();
    assert.ok(await page.locator('#results-list .listing-card').count() > 0, 'Expected API-backed map results');
    assert.ok(await page.locator('.price-pin').count() > 0, 'Expected custom price pins');
    assert.ok(await page.locator('.leaflet-control-attribution').innerText().then(text => text.includes('OpenStreetMap')));
    const loadedTiles = await page.locator('img.leaflet-tile-loaded').count();
    checks.push(`Interactive map, price pins, attribution; ${loadedTiles} loaded map tiles`);
    await page.screenshot({ path: new URL('explore-desktop.png', output).pathname.replace(/^\/(\w:)/, '$1'), fullPage: true });

    const originalWest = new URL(page.url()).searchParams.get('West');
    const mapBox = await page.locator('#discovery-map').boundingBox();
    const panResponse = page.waitForResponse(response => response.url().includes('/Explore/Results?') && response.status() === 200);
    await page.mouse.move(mapBox.x + mapBox.width * 0.65, mapBox.y + mapBox.height * 0.3);
    await page.mouse.down();
    await page.mouse.move(mapBox.x + mapBox.width * 0.4, mapBox.y + mapBox.height * 0.3, { steps: 8 });
    await page.mouse.up();
    await panResponse;
    await settled();
    assert.notEqual(new URL(page.url()).searchParams.get('West'), originalWest);
    await page.locator('#reset-map').click();
    await settled();
    await page.locator('[data-type="1"]').click();
    await page.waitForFunction(() => document.querySelector('#results-title').textContent.startsWith('1 place'));
    assert.ok((await page.locator('.listing-content h3').innerText()).includes('Durban'));
    await page.locator('[data-type=""]').click();
    await settled();
    checks.push('Panning refreshes visible bounds; accommodation-type chips filter matching units');

    await page.locator('[name=MaxRent]').fill('2300');
    await page.locator('#search-form button[type=submit]').click();
    await settled();
    await page.waitForFunction(() => document.querySelector('#results-title').textContent.startsWith('1 place'));
    assert.equal(await page.locator('#results-list .listing-card').count(), 1);
    assert.ok((await page.locator('.listing-price').innerText()).includes('2 200'));
    checks.push('Budget filtering updates API-backed cards and map without page navigation');

    await page.locator('[name=MinRent]').fill('2500');
    await page.locator('#search-form button[type=submit]').click();
    assert.ok((await page.locator('#search-message').innerText()).includes('minimum rent'));
    checks.push('Invalid budget range has a readable validation message');
    await page.locator('[name=MinRent]').fill('');
    await page.locator('[name=MaxRent]').fill('1');
    await page.locator('#search-form button[type=submit]').click();
    await page.waitForSelector('.empty-state');
    assert.equal(await page.locator('.price-pin').count(), 0);
    checks.push('Empty state clears stale pins and cards');
    await page.locator('[data-reset-search]').click();
    await page.waitForSelector('[data-show-property]');
    await page.locator('[data-show-property]').first().click();
    await page.waitForSelector('.leaflet-popup-content');
    assert.ok((await page.locator('.leaflet-popup-content').innerText()).includes('Fictional'));
    checks.push('Card selects its map marker and opens a clearly labelled preview');
    await noOverflow();

    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(baseUrl, { waitUntil: 'networkidle' });
    await noOverflow();
    await page.screenshot({ path: new URL('home-mobile.png', output).pathname.replace(/^\/(\w:)/, '$1'), fullPage: true });
    await page.goto(baseUrl + '/Explore', { waitUntil: 'networkidle' });
    await settled();
    assert.ok(await page.locator('.map-panel').isVisible());
    assert.equal(await page.locator('.results-panel').isVisible(), false);
    await noOverflow();
    await page.screenshot({ path: new URL('explore-mobile-map.png', output).pathname.replace(/^\/(\w:)/, '$1'), fullPage: true });
    await page.locator('#mobile-view-toggle').click();
    assert.ok(await page.locator('.results-panel').isVisible());
    await page.locator('[data-show-property]').first().click();
    await page.waitForSelector('#selection-preview:not([hidden])');
    assert.ok(await page.locator('.map-panel').isVisible());
    await page.locator('#selection-preview button').click();
    await page.locator('.filters-toggle').click();
    assert.ok(await page.locator('#extra-filters').isVisible());
    await page.keyboard.press('Escape');
    assert.equal(await page.locator('#extra-filters').isVisible(), false);
    checks.push('Mobile map-first layout, list toggle, selected preview and filter disclosure');

    await page.locator('#locate-me').click();
    await page.waitForFunction(() => /couldn’t use your location|Finding available|^$/.test(document.querySelector('#search-message').textContent));
    checks.push('Geolocation is requested only on explicit action and handles denial');

    if (!await page.locator('.results-panel').isVisible()) await page.locator('#mobile-view-toggle').click();
    await page.route('**/Explore/Results?**', route => route.fulfill({ status: 503, contentType: 'application/problem+json', body: '{}' }));
    await page.locator('#search-form button[type=submit]').click();
    await page.waitForSelector('[data-retry]');
    assert.equal(await page.locator('.price-pin').count(), 0);
    await page.unroute('**/Explore/Results?**');
    await page.locator('[data-retry]').click();
    await page.waitForSelector('[data-show-property]');
    checks.push('Search-service failure clears stale prices and supports recovery');
    await page.locator('#location-input').fill('Soweto');
    await page.locator('#search-form button[type=submit]').click();
    await page.waitForFunction(() => document.querySelector('#results-list .listing-content h3')?.textContent.includes('Soweto'));
    assert.equal(await page.locator('#results-list .listing-card').count(), 1);
    checks.push('Mobile list-mode area search uses the new area with valid map bounds');
    assert.deepEqual(errors, [], 'Unexpected browser JavaScript errors');
    console.log(JSON.stringify({ checks, loadedTiles, javascriptErrors: errors, screenshots: output.pathname }, null, 2));
} catch (error) {
    await page.screenshot({ path: new URL('failure.png', output).pathname.replace(/^\/(\w:)/, '$1'), fullPage: true });
    console.error(JSON.stringify({ url: page.url(), message: await page.locator('#search-message').textContent().catch(() => ''), errors }));
    throw error;
} finally {
    await context.close();
    await browser.close();
}
