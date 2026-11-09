import { chromium } from 'playwright-core';
import { mkdir } from 'node:fs/promises';
import assert from 'node:assert/strict';

const origin = process.env.KHAYAMAP_QA_URL || 'https://localhost:5472';
const apiOrigin = process.env.KHAYAMAP_QA_API_URL || 'https://localhost:5481';
const artifacts = new URL('../../artifacts/phase-5/', import.meta.url);
await mkdir(artifacts, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const errors = [];
const password = 'Browser-Only-Password42!';
const tag = Date.now();
const tenantEmail = `tenant-${tag}@example.invalid`;
const landlordEmail = `landlord-${tag}@example.invalid`;
const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
const page = await context.newPage();
page.on('pageerror', error => errors.push(error.message));
const apiPage = await (await browser.newContext()).newPage();
// Use the browser's normal trusted HTTPS certificate path. Never disable TLS validation.
await apiPage.goto(`${apiOrigin}/api/v1/health`);
async function api(path, method = 'GET', body, token) {
  return apiPage.evaluate(async ({ path, method, body, token }) => {
    const response = await fetch(`/api/v1/auth/${path}`, { method,
      headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
      ...(body ? { body: JSON.stringify(body) } : {}) });
    const text = await response.text();
    return { status: response.status, body: text ? JSON.parse(text) : null, cache: response.headers.get('cache-control') };
  }, { path, method, body, token });
}
async function register(email, type) {
  await page.goto(`${origin}/Account/Register`);
  await page.locator(`input[name=AccountType][value=${type}]`).check();
  await page.getByLabel('First name', { exact: true }).fill('Lerato');
  await page.getByLabel('Last name', { exact: true }).fill('Mokoena');
  await page.getByLabel('Email address', { exact: true }).fill(email);
  await page.getByLabel('Password', { exact: true }).fill(password);
  await page.getByLabel('Confirm password', { exact: true }).fill(password);
  await Promise.all([page.waitForURL('**/Account/Login'), page.getByRole('button', { name: 'Create account' }).click()]);
  assert.match(await page.locator('main').innerText(), /Your account is ready/);
}
async function login(email, returnUrl = '') {
  await page.goto(`${origin}/Account/Login${returnUrl ? `?returnUrl=${encodeURIComponent(returnUrl)}` : ''}`);
  await page.getByLabel('Email address', { exact: true }).fill(email);
  await page.getByLabel('Password', { exact: true }).fill(password);
  await Promise.all([page.waitForURL('**/Account/Profile'), page.getByRole('button', { name: 'Sign in', exact: false }).click()]);
}
try {
  const httpOrigin = new URL(origin); httpOrigin.protocol = 'http:'; httpOrigin.port = Number(httpOrigin.port) - 1;
  await page.goto(`${httpOrigin.origin}/Account/Login`);
  assert.equal(new URL(page.url()).origin, origin, 'HTTP account pages redirect to the configured HTTPS port');
  const apiHttpOrigin = new URL(apiOrigin); apiHttpOrigin.protocol = 'http:'; apiHttpOrigin.port = Number(apiHttpOrigin.port) - 1;
  const httpPage = await (await browser.newContext()).newPage();
  await httpPage.goto(`${apiHttpOrigin.origin}/api/v1/health`);
  assert.equal(await httpPage.evaluate(() => fetch('/api/v1/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' }).then(r => r.status)), 403);
  await httpPage.context().close();
  await page.goto(`${origin}/Account/Profile`);
  assert.match(page.url(), /Account\/Login/);
  assert.equal((await api('me')).status, 401);
  assert.equal((await api('me', 'GET', undefined, 'fabricated')).status, 401);
  const invalidRole = await api('register', 'POST', { email: `invalid-${tag}@example.invalid`, password,
    firstName: 'Invalid', lastName: 'Role', accountType: 2 });
  assert.equal(invalidRole.status, 400);
  const csrfLogin = await page.evaluate(() => fetch('/Account/Login', { method: 'POST', body: new URLSearchParams({ Email: 'anything@example.invalid', Password: 'anything' }) }).then(r => r.status));
  assert.equal(csrfLogin, 400);

  await register(tenantEmail, 'Tenant');
  await login(tenantEmail, 'https://example.com/untrusted');
  assert.equal(new URL(page.url()).origin, origin);
  assert.match(await page.locator('main').innerText(), /Tenant/);
  assert.equal(await page.locator('[name=LandlordDisplayName]').count(), 0);
  const cookie = (await context.cookies()).find(c => c.name === '__Host-KhayaMap.Session');
  assert.ok(cookie && cookie.httpOnly && cookie.secure && cookie.sameSite === 'Strict' && cookie.path === '/');
  assert.ok(cookie.value.length < 1000, 'Only an opaque session reference should be sent to the browser');
  assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0);
  assert.ok(!(await page.content()).includes('access_token'));
  const csrfProfile = await page.evaluate(() => fetch('/Account/Profile', { method: 'POST', body: new URLSearchParams({ FirstName: 'Intruder' }) }).then(r => r.status));
  const csrfLogout = await page.evaluate(() => fetch('/Account/Logout', { method: 'POST' }).then(r => r.status));
  assert.equal(csrfProfile, 400); assert.equal(csrfLogout, 400);
  assert.equal(await page.evaluate(() => fetch('/Account/Logout').then(r => r.status)), 405);

  const oldProfile = await page.locator('form[action="/Account/Profile"]').evaluate(form => Object.fromEntries(new FormData(form)));
  await page.getByLabel('First name', { exact: true }).fill('Naledi');
  await page.getByLabel('Phone number (optional)', { exact: true }).fill('+27821234567');
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Save profile' }).click()]);
  assert.equal(await page.getByLabel('First name', { exact: true }).inputValue(), 'Naledi');
  assert.match(await page.locator('main').innerText(), /has been saved/);
  const staleStatus = await page.evaluate(async data => (await fetch('/Account/Profile', { method: 'POST', body: new URLSearchParams(data) })).status, oldProfile);
  assert.equal(staleStatus, 409);
  await page.screenshot({ path: new URL('tenant-desktop.png', artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true });

  // A second bearer login is revoked by the MVC logout, including the still-valid cryptographic token.
  const tenantToken = (await api('login', 'POST', { email: tenantEmail, password })).body.accessToken;
  assert.equal((await api('me', 'GET', undefined, tenantToken)).status, 200);
  await Promise.all([page.waitForURL('**/Account/Login'), page.getByRole('button', { name: 'Sign out of all sessions' }).click()]);
  assert.equal((await api('me', 'GET', undefined, tenantToken)).status, 401);
  assert.ok(!(await context.cookies()).some(c => c.name === '__Host-KhayaMap.Session'));
  // Replay the previous MVC cookie: the server-side ticket was removed.
  const replay = await browser.newContext(); await replay.addCookies([cookie]);
  const replayPage = await replay.newPage(); await replayPage.goto(`${origin}/Account/Profile`);
  assert.match(replayPage.url(), /Account\/Login/); await replay.close();

  await register(landlordEmail, 'Landlord'); await login(landlordEmail);
  assert.match(await page.locator('main').innerText(), /Unverified/);
  await page.getByLabel('Display name', { exact: true }).fill('Lerato’s homes');
  await page.getByLabel('About you (optional)', { exact: true }).fill('<script>window.profileXss = true</script>');
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Save profile' }).click()]);
  assert.equal(await page.evaluate(() => window.profileXss), undefined);
  assert.match(await page.locator('main').innerText(), /Unverified/);
  const landlordToken = (await api('login', 'POST', { email: landlordEmail, password })).body.accessToken;
  const landlord = (await api('me', 'GET', undefined, landlordToken)).body;
  assert.deepEqual(landlord.roles, ['Landlord']);
  const tenantNewToken = (await api('login', 'POST', { email: tenantEmail, password })).body.accessToken;
  const tenant = (await api('me', 'GET', undefined, tenantNewToken)).body;
  const malicious = { firstName: 'Still tenant', lastName: 'Mokoena', version: tenant.version,
    userId: landlord.userId, roles: ['Administrator'], verificationStatus: 'Verified' };
  assert.equal((await api('me', 'PUT', malicious, tenantNewToken)).status, 204);
  const after = (await api('me', 'GET', undefined, tenantNewToken)).body;
  assert.equal(after.userId, tenant.userId); assert.deepEqual(after.roles, ['Tenant']); assert.equal(after.landlord, null);
  assert.equal((await api('me', 'GET', undefined, landlordToken)).body.firstName, 'Lerato');
  assert.equal((await api('me', 'GET', undefined, landlordToken)).body.landlord.verificationStatus, 'Unverified');

  await page.setViewportSize({ width: 390, height: 844 });
  await page.reload();
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No mobile overflow');
  await page.screenshot({ path: new URL('landlord-mobile.png', artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true });
  await page.getByRole('button', { name: 'Sign out of all sessions' }).click();
  await page.goto(`${origin}/Account/Login`);
  await page.getByLabel('Email address', { exact: true }).fill(tenantEmail);
  await page.getByLabel('Password', { exact: true }).fill('Wrong-Password42!');
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Sign in', exact: false }).click()]);
  assert.match(await page.locator('main').innerText(), /Unable to sign in/);
  assert.equal(await page.getByLabel('Password', { exact: true }).inputValue(), '');
  let limited = false;
  for (let i = 0; i < 35; i++) {
    if ((await api('login', 'POST', { email: `unknown-${tag}@example.invalid`, password })).status === 429) { limited = true; break; }
  }
  assert.ok(limited, 'Account endpoint rate limiting is active');
  assert.deepEqual(errors, []);
  console.log('PASS: HTTPS tenant/landlord registration and login, server sessions, CSRF, cookie flags, safe redirects, profile persistence and conflict, role/owner tampering, escaped text, logout/replay/revocation, mobile layout, generic errors, rate limits.');
} catch (error) {
  await page.screenshot({ path: new URL('failure.png', artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true }).catch(() => {});
  throw error;
} finally { await browser.close(); }
