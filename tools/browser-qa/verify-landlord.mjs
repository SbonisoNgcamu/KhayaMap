import { chromium } from 'playwright-core';
import { mkdir } from 'node:fs/promises';
import assert from 'node:assert/strict';
const origin = process.env.KHAYAMAP_QA_URL || 'https://localhost:5572';
const apiOrigin = process.env.KHAYAMAP_QA_API_URL || 'https://localhost:5581';
const artifacts = new URL('../../artifacts/phase-6/', import.meta.url);
await mkdir(artifacts, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
const page = await context.newPage();
const apiPage = await (await browser.newContext()).newPage();
await apiPage.goto(`${apiOrigin}/api/v1/health`);
const errors = []; page.on('pageerror', error => errors.push(error.message));
const password = 'Browser-Only-Password42!';
const tag = Date.now();
const alpha = `alpha-${tag}@example.invalid`, beta = `beta-${tag}@example.invalid`, tenant = `tenant-${tag}@example.invalid`;
async function api(path, method = 'GET', body, token) {
  return apiPage.evaluate(async ({ path, method, body, token }) => {
    const response = await fetch(`/api/v1/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, ...(body ? { body: JSON.stringify(body) } : {}) });
    const text = await response.text();
    return { status: response.status, body: text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : null, cache: response.headers.get('cache-control') };
  }, { path, method, body, token });
}
async function loginToken(email) { const result = await api('auth/login', 'POST', { email, password }); assert.equal(result.status, 200); return result.body.accessToken; }
async function clickSave(name) { await Promise.all([page.waitForNavigation(), page.getByRole('button', { name, exact: false }).click()]); }
async function screenshot(name) { await page.screenshot({ path: new URL(name, artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true }); }
async function fixture(color) {
  const data = await page.evaluate(color => { const canvas = document.createElement('canvas'); canvas.width = 640; canvas.height = 360; const ctx = canvas.getContext('2d'); ctx.fillStyle = color; ctx.fillRect(0, 0, 640, 360); ctx.fillStyle = 'white'; ctx.font = '26px sans-serif'; ctx.fillText('Browser test fixture — not a property photo', 35, 170); return canvas.toDataURL('image/png').split(',')[1]; }, color);
  return { name: 'fixture.png', mimeType: 'image/png', buffer: Buffer.from(data, 'base64') };
}
try {
  for (const [email, accountType] of [[alpha, 1], [beta, 1], [tenant, 0]]) {
    assert.equal((await api('auth/register', 'POST', { email, password, firstName: 'Lerato', lastName: 'Test', accountType })).status, 201);
  }
  const tokenA = await loginToken(alpha), tokenB = await loginToken(beta), tokenT = await loginToken(tenant);
  assert.equal((await api('properties/mine')).status, 401);
  assert.equal((await api('properties/mine', 'GET', undefined, tokenT)).status, 403);
  await page.goto(`${origin}/Landlord`); assert.match(page.url(), /Account\/Login/);
  await page.getByLabel('Email address', { exact: true }).fill(alpha); await page.getByLabel('Password', { exact: true }).fill(password);
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Sign in', exact: false }).click()]);
  await page.goto(`${origin}/Landlord`);
  assert.match(await page.locator('main').innerText(), /Create your first property/);
  await page.getByRole('link', { name: 'Create your first property' }).click();
  const missingCsrf = await page.evaluate(() => fetch('/Landlord/Create', { method: 'POST', body: new URLSearchParams({ Title: 'CSRF attempt' }) }).then(r => r.status)); assert.equal(missingCsrf, 400);
  await page.getByLabel('Property title', { exact: true }).fill('Browser QA garden cottage');
  await page.getByLabel('Property description', { exact: true }).fill('A fictional garden cottage for an isolated browser verification only.');
  await clickSave('Save draft');
  assert.match(page.url(), /step=2/);
  const id = Number(new URL(page.url()).pathname.match(/Properties\/(\d+)/)[1]);
  await page.getByLabel('Area or locality', { exact: true }).fill('Test Glenwood, Durban');
  await page.getByLabel('Private street address', { exact: true }).fill('PRIVATE browser-test address');
  await page.getByLabel('Suburb / area (optional)', { exact: true }).selectOption({ index: 1 });
  await page.getByLabel('Private latitude', { exact: true }).fill('-29.853456');
  await page.getByLabel('Private longitude', { exact: true }).fill('30.987654');
  await page.getByLabel('Private longitude', { exact: true }).blur();
  assert.equal(await page.locator('#landlord-location-map .leaflet-marker-draggable').count(), 1);
  assert.ok(await page.locator('#landlord-location-map .leaflet-overlay-pane path').count() > 0);
  await screenshot('location-desktop.png');
  await clickSave('Save location'); assert.match(page.url(), /step=3/);
  await page.getByRole('link', { name: 'Add a unit' }).click();
  await page.getByLabel('Unit name', { exact: true }).fill('Garden cottage');
  await page.getByLabel('Accommodation type', { exact: true }).selectOption({ index: 1 });
  await page.getByLabel('Unit description', { exact: true }).fill('A fictional spacious cottage, with a private entrance.');
  await page.getByLabel('Bedrooms', { exact: true }).fill('1'); await page.getByLabel('Bathrooms', { exact: true }).fill('1');
  await page.getByLabel('Monthly rent (R)', { exact: true }).fill('2500.25');
  await page.getByLabel('Once-off deposit (R)', { exact: true }).fill('3000.50');
  await page.getByLabel('Other monthly charges (R)', { exact: true }).fill('120.75');
  await page.locator('input[name="Input.AmenityIds"]').first().check();
  await clickSave('Save rental unit'); assert.match(page.url(), /step=3/);
  let owned = (await api(`properties/${id}`, 'GET', undefined, tokenA)).body;
  assert.equal(owned.units[0].details.monthlyRent, 2500.25, 'HTML numeric values retain cents under host regional settings');
  assert.equal(owned.location.latitude, -29.853456); assert.equal(owned.publicLatitude, -29.85);
  const unitId = owned.units[0].id;
  assert.equal((await api(`listings/${id}`)).status, 404);
  assert.equal((await api(`properties/${id}`, 'GET', undefined, tokenB)).status, 404);
  assert.equal((await api(`properties/${id}`, 'PUT', { ...owned.info, title: 'Attempted takeover', landlordProfileId: 123, status: 'Published' }, tokenB)).status, 404);
  // Save an API change while the browser still has the older aggregate version.
  assert.equal((await api(`properties/${id}`, 'PUT', { ...owned.info, title: owned.info.title }, tokenA)).status, 204);
  await clickSave('Mark unavailable');
  assert.match(await page.locator('main').innerText(), /changed.*another session|Reload/i);
  await page.getByRole('link', { name: 'Reload saved version', exact: true }).click();
  await clickSave('Mark unavailable'); await clickSave('Mark available');
  await page.getByRole('link', { name: 'Continue to prices' }).click();
  await page.getByRole('link', { name: 'Edit prices', exact: true }).click();
  await page.getByLabel('Monthly rent (R)', { exact: true }).fill('2750.75'); await clickSave('Save rental unit');
  assert.match(page.url(), /step=4/);
  await page.getByRole('link', { name: 'Continue to amenities' }).click();
  await page.locator('input[name="Amenities.AmenityIds"]').first().check(); await clickSave('Save amenities');
  assert.match(page.url(), /step=6/);
  const firstPhoto = await fixture('#007f70'), secondPhoto = await fixture('#142d39');
  await page.getByLabel('Choose photos', { exact: true }).setInputFiles([firstPhoto, secondPhoto]);
  assert.equal(await page.locator('#photo-previews img').count(), 2); await clickSave('Upload photos');
  assert.equal(await page.locator('.managed-photo').count(), 2);
  await page.waitForFunction(() => [...document.querySelectorAll('.managed-photo>img')].every(i => i.complete && i.naturalWidth > 0));
  const card = page.locator('.managed-photo').nth(1);
  await card.getByLabel('Photo description').fill('Updated test fixture description');
  await card.getByLabel('Position (0 is first)').fill('0'); await card.getByLabel('Cover photo', { exact: true }).check();
  await Promise.all([page.waitForNavigation(), card.getByRole('button', { name: 'Save photo details' }).click()]);
  assert.equal(await page.locator('.managed-photo').first().getByLabel('Photo description').inputValue(), 'Updated test fixture description');
  await Promise.all([page.waitForNavigation(), page.locator('.managed-photo').nth(1).getByRole('button', { name: 'Delete photo' }).click()]);
  assert.equal(await page.locator('.managed-photo').count(), 1);
  await page.getByLabel('Add photos to').selectOption(String(unitId));
  await page.getByLabel('Choose photos', { exact: true }).setInputFiles(firstPhoto); await clickSave('Upload photos');
  assert.equal(await page.locator('.managed-photo').count(), 2);
  owned = (await api(`properties/${id}`, 'GET', undefined, tokenA)).body;
  assert.equal(owned.images.length, 1); assert.equal(owned.units[0].images.length, 1); assert.equal(owned.units[0].details.monthlyRent, 2750.75);
  assert.ok(!JSON.stringify(owned).includes('storageKey'));
  const imageId = owned.images[0].id;
  assert.equal((await api(`listings/${id}/images/${imageId}`)).status, 404);
  const privateImage = await apiPage.evaluate(async ({ id, imageId, token }) => { const r = await fetch(`/api/v1/properties/${id}/images/${imageId}?thumbnail=true`, { headers: { Authorization: `Bearer ${token}` } }); return { status: r.status, type: r.headers.get('content-type'), cache: r.headers.get('cache-control'), sniff: r.headers.get('x-content-type-options') }; }, { id, imageId, token: tokenA });
  assert.equal(privateImage.status, 200); assert.equal(privateImage.type, 'image/jpeg'); assert.equal(privateImage.sniff, 'nosniff'); assert.match(privateImage.cache, /no-store/);
  await screenshot('photos-desktop.png');
  await page.getByLabel('Choose photos', { exact: true }).setInputFiles({ name: 'fake.png', mimeType: 'image/png', buffer: Buffer.from('<script>not a photo</script>') }); await clickSave('Upload photos');
  assert.match(await page.locator('main').innerText(), /could not be decoded|damaged|photo/);
  assert.equal(await page.locator('.managed-photo').count(), 2);
  await page.getByRole('link', { name: 'Review your listing' }).click();
  assert.equal(await page.getByRole('button', { name: 'Submit for approval' }).isEnabled(), true);
  await clickSave('Submit for approval');
  assert.match(await page.locator('main').innerText(), /awaiting approval/);
  owned = (await api(`properties/${id}`, 'GET', undefined, tokenA)).body;
  assert.equal(owned.status, 'PendingApproval');
  assert.equal((await api(`properties/${id}`, 'PUT', owned.info, tokenA)).status, 409);
  assert.equal((await api(`listings/${id}`)).status, 404);
  await screenshot('submitted-desktop.png');
  await clickSave('Withdraw submission to edit');
  assert.equal((await api(`properties/${id}`, 'GET', undefined, tokenA)).body.status, 'Draft');
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(`${origin}/Landlord`); assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot('dashboard-mobile.png');
  await page.goto(`${origin}/Landlord/Properties/${id}?step=6`); assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  for (const image of await page.locator('.managed-photo>img').all()) { await image.scrollIntoViewIfNeeded(); await image.evaluate(img => img.complete && img.naturalWidth > 0 ? Promise.resolve() : new Promise((resolve, reject) => { img.onload = resolve; img.onerror = reject; })); }
  await page.evaluate(() => scrollTo(0, 0)); await screenshot('photos-mobile.png');
  const tenantContext = await browser.newContext(); const tenantPage = await tenantContext.newPage();
  await tenantPage.goto(`${origin}/Account/Login`); await tenantPage.getByLabel('Email address', { exact: true }).fill(tenant); await tenantPage.getByLabel('Password', { exact: true }).fill(password);
  await Promise.all([tenantPage.waitForNavigation(), tenantPage.getByRole('button', { name: 'Sign in', exact: false }).click()]);
  const denied = await tenantPage.goto(`${origin}/Landlord`); assert.equal(denied.status(), 403); await tenantContext.close();
  assert.deepEqual(errors, []);
  console.log('PASS: landlord wizard, exact/private location, decimal prices, amenities, availability, stale edits, property/unit photos and previews, cover/order/delete, malformed upload, draft/public isolation, owner/role/CSRF protection, audited submission/withdrawal, desktop/mobile.');
} catch (error) { await screenshot('failure.png').catch(() => {}); console.log('FAIL:', error.stack || error.message); process.exitCode = 1; }
finally { await browser.close(); }
