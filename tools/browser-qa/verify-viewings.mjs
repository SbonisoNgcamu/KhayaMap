import { chromium } from 'playwright-core';
import { mkdir } from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
import assert from 'node:assert/strict';
import { verifySwagger } from './swagger-checks.mjs';
const origin = process.env.KHAYAMAP_QA_URL || 'https://localhost:5672';
const apiOrigin = process.env.KHAYAMAP_QA_API_URL || 'https://localhost:5681';
const database = process.env.KHAYAMAP_QA_DATABASE;
assert.match(database || '', /^KhayaMap_Test_Viewings_[a-f0-9]{32}$/);
const artifacts = new URL('../../artifacts/phase-7/', import.meta.url); await mkdir(artifacts, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
const page = await context.newPage();
const landlordContext = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
const landlordPage = await landlordContext.newPage();
const apiPage = await (await browser.newContext()).newPage(); await apiPage.goto(`${apiOrigin}/api/v1/health`);
const errors = []; for (const p of [page, landlordPage]) p.on('pageerror', e => errors.push(e.message));
const tag = Date.now(), password = 'Browser-Only-Password42!';
const landlord = `ll-${tag}@example.invalid`, tenant = `ta-${tag}@example.invalid`, otherTenant = `tb-${tag}@example.invalid`, otherLandlord = `other-${tag}@example.invalid`;
async function api(path, method = 'GET', body, token) {
  return apiPage.evaluate(async ({ path, method, body, token }) => {
    const r = await fetch(`/api/v1/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, ...(body ? { body: JSON.stringify(body) } : {}) });
    const text = await r.text(); return { status: r.status, body: text && r.headers.get('content-type')?.includes('json') ? JSON.parse(text) : null };
  }, { path, method, body, token });
}
async function token(email) { const r = await api('auth/login', 'POST', { email, password }); assert.equal(r.status, 200); return r.body.accessToken; }
async function signIn(p, email) { if (!p.url().includes('/Account/Login')) await p.goto(`${origin}/Account/Login`); await p.getByLabel('Email address', { exact: true }).fill(email); await p.getByLabel('Password', { exact: true }).fill(password); await Promise.all([p.waitForNavigation(), p.getByRole('button', { name: 'Sign in', exact: false }).click()]); }
async function submit(p, name) { await Promise.all([p.waitForNavigation(), p.getByRole('button', { name, exact: false }).click()]); }
async function screenshot(p, name) { await p.screenshot({ path: new URL(name, artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true }); }
try {
  for (const [email, accountType] of [[landlord, 1], [tenant, 0], [otherTenant, 0], [otherLandlord, 1]])
    assert.equal((await api('auth/register', 'POST', { email, password, accountType, firstName: 'Lerato', lastName: 'Test' })).status, 201);
  const ll = await token(landlord), ta = await token(tenant), tb = await token(otherTenant), foreign = await token(otherLandlord);
  await verifySwagger(browser, apiOrigin, ta);
  // Published fixtures exist ONLY inside the regex-validated test database. There is no application approval bypass.
  const seed = `SET NOCOUNT ON; DECLARE @landlord bigint=(SELECT l.Id FROM LandlordProfiles l JOIN AspNetUsers u ON u.Id=l.UserId WHERE u.NormalizedEmail=UPPER('${landlord}'));
    DECLARE @tenant nvarchar(450)=(SELECT Id FROM AspNetUsers WHERE NormalizedEmail=UPPER('${tenant}'));
    INSERT INTO Addresses(AddressLine1,LocalityText,Latitude,Longitude,LocationAccuracy) VALUES(N'PRIVATE VIEWING FIXTURE ADDRESS',N'Isolated browser test area',-29.853456,30.987654,1);
    DECLARE @address bigint=SCOPE_IDENTITY();
    INSERT INTO Properties(LandlordProfileId,AddressId,Title,Description,Status,PublicLocationVisibility,PublicLatitude,PublicLongitude,IsDemonstration,PublishedAt)
      VALUES(@landlord,@address,N'Browser viewing fixture - not a real listing',N'Only for the isolated viewing browser checks.',2,0,-29.85,30.99,0,SYSUTCDATETIME());
    DECLARE @property bigint=SCOPE_IDENTITY(), @type bigint=(SELECT TOP(1) Id FROM AccommodationTypes WHERE IsActive=1 ORDER BY Id);
    INSERT INTO RentalUnits(PropertyId,AccommodationTypeId,UnitName,Description,MonthlyRent,DepositAmount,AdditionalMonthlyCharges,Bedrooms,Bathrooms,MaximumOccupants,IsFurnished,IsAvailable,Status)
      VALUES(@property,@type,N'Test cottage A',N'Isolated test unit',2500,2500,0,1,1,1,0,1,1),(@property,@type,N'Test cottage B',N'Isolated test unit',2500,2500,0,1,1,1,0,1,1),(@property,@type,N'Past viewing fixture',N'Isolated test unit',2500,2500,0,1,1,1,0,1,1);
    INSERT INTO ViewingRequests(RentalUnitId,TenantUserId,PreferredStartTime,PreferredEndTime,Status,ConfirmedStartTime,ConfirmedEndTime)
      SELECT Id,@tenant,DATEADD(hour,-3,SYSUTCDATETIME()),DATEADD(hour,-2,SYSUTCDATETIME()),1,DATEADD(hour,-3,SYSUTCDATETIME()),DATEADD(hour,-2,SYSUTCDATETIME()) FROM RentalUnits WHERE PropertyId=@property AND UnitName=N'Past viewing fixture';`;
  execFileSync('sqlcmd', ['-S', 'lpc:.\\SQLEXPRESS', '-E', '-I', '-b', '-d', database, '-Q', seed], { encoding: 'utf8' });
  const propertyId = (await api('properties/mine', 'GET', undefined, ll)).body.items[0].id;
  const property = (await api(`properties/${propertyId}`, 'GET', undefined, ll)).body;
  const unit = property.units.find(u => u.details.unitName === 'Test cottage A').id;
  const unitB = property.units.find(u => u.details.unitName === 'Test cottage B').id;
  const past = (await api('viewings/landlord', 'GET', undefined, ll)).body.items.find(v => v.unitName === 'Past viewing fixture').id;
  assert.equal((await api('viewings/mine')).status, 401); assert.equal((await api('viewings/mine', 'GET', undefined, ll)).status, 403);
  await page.goto(`${origin}/Properties/${propertyId}`); assert.equal(await page.getByRole('link', { name: 'Request a viewing', exact: true }).count(), 3);
  await page.getByRole('link', { name: 'Request a viewing', exact: true }).first().click(); assert.match(page.url(), /Account\/Login/);
  await signIn(page, tenant); assert.equal(new URL(page.url()).pathname, `/Viewings/Request/${unit}`);
  const date = new Date(Date.now() + 48 * 3600e3 + 2 * 3600e3).toISOString().slice(0, 10);
  await page.getByLabel('Preferred start', { exact: true }).fill(`${date}T10:00`); await page.getByLabel('Preferred end', { exact: true }).fill(`${date}T10:30`);
  await page.getByLabel('Message to the landlord (optional)', { exact: true }).fill('A private browser-test message.');
  const csrf = await page.evaluate(unit => fetch(`/Viewings/Request/${unit}`, { method: 'POST', body: new URLSearchParams({ StartLocal: '2027-01-01T10:00' }) }).then(r => r.status), unit); assert.equal(csrf, 400);
  await screenshot(page, 'request-desktop.png'); await submit(page, 'Send viewing request');
  const id = Number(new URL(page.url()).pathname.match(/Viewings\/(\d+)/)[1]); assert.ok(id);
  assert.match(await page.locator('main').innerText(), /Pending/); assert.match(await page.locator('main').innerText(), /not a confirmed appointment/);
  assert.ok(!(await page.locator('main').innerText()).includes('PRIVATE VIEWING FIXTURE ADDRESS'));
  const payload = { rentalUnitId: unit, preferredStartTime: `${date}T10:00:00+02:00`, preferredEndTime: `${date}T10:30:00+02:00` };
  assert.equal((await api('viewings', 'POST', payload, ta)).status, 409);
  assert.equal((await api(`viewings/${id}`, 'GET', undefined, tb)).status, 404);
  assert.equal((await api(`viewings/${id}/decision`, 'PATCH', { version: 'fake', decision: 1 }, foreign)).status, 404);
  const second = (await api('viewings', 'POST', { ...payload, rentalUnitId: unitB }, tb)).body.id;
  await signIn(landlordPage, landlord); await landlordPage.goto(`${origin}/Viewings/${id}`);
  await landlordPage.getByLabel('Action', { exact: true }).selectOption('Confirm');
  await landlordPage.getByLabel('Response to the tenant (optional)', { exact: true }).fill('<script>window.viewingXss = true</script> Please meet at the agreed time.');
  await submit(landlordPage, 'Update request'); assert.match(await landlordPage.locator('main').innerText(), /Confirmed/);
  await page.reload(); assert.match(await page.locator('main').innerText(), /Confirmed/); assert.equal(await page.evaluate(() => window.viewingXss), undefined);
  let secondDetail = (await api(`viewings/${second}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`viewings/${second}/decision`, 'PATCH', { version: secondDetail.version, decision: 1 }, ll)).status, 409);
  assert.equal((await api('notifications', 'GET', undefined, tb)).body.totalCount, 0);
  await screenshot(page, 'confirmed-desktop.png');
  const cancelCsrf = await page.evaluate(id => fetch(`/Viewings/${id}/Cancel`, { method: 'POST' }).then(r => r.status), id); assert.equal(cancelCsrf, 400);
  await submit(page, 'Cancel viewing request'); assert.match(await page.locator('main').innerText(), /Cancelled/);
  secondDetail = (await api(`viewings/${second}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`viewings/${second}/decision`, 'PATCH', { version: secondDetail.version, decision: 1 }, ll)).status, 204);
  const future = (await api(`viewings/${second}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`viewings/${second}/decision`, 'PATCH', { version: future.version, decision: 4 }, ll)).status, 409);
  const third = (await api('viewings', 'POST', { ...payload, preferredStartTime: `${date}T12:00:00+02:00`, preferredEndTime: `${date}T12:30:00+02:00`, tenantUserId: 'forged', status: 'Completed' }, ta)).body.id;
  assert.equal((await api(`viewings/${third}`, 'GET', undefined, ta)).body.status, 'Pending');
  assert.equal((await api(`viewings/${third}`, 'GET', undefined, tb)).status, 404);
  await landlordPage.goto(`${origin}/Viewings/${third}`); await landlordPage.getByLabel('Action', { exact: true }).selectOption('Decline'); await submit(landlordPage, 'Update request');
  assert.match(await landlordPage.locator('main').innerText(), /Declined/);
  await landlordPage.goto(`${origin}/Viewings/${past}`); await landlordPage.getByLabel('Action', { exact: true }).selectOption('Complete'); await submit(landlordPage, 'Update request');
  assert.match(await landlordPage.locator('main').innerText(), /Completed/);
  await landlordPage.goto(`${origin}/Viewings/Landlord?status=Completed`); assert.equal(await landlordPage.locator('.viewing-cards article').count(), 1);
  await page.goto(`${origin}/Notifications`); const before = (await api('notifications', 'GET', undefined, ta)).body;
  assert.ok(before.unreadCount > 0); const note = before.items.find(n => !n.isRead);
  assert.equal((await api(`notifications/${note.id}/read`, 'PATCH', { version: note.version }, tb)).status, 404);
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Mark as read', exact: true }).first().click()]);
  assert.equal((await api('notifications', 'GET', undefined, ta)).body.unreadCount, before.unreadCount - 1);
  await screenshot(page, 'notifications-desktop.png');
  await page.setViewportSize({ width: 390, height: 844 }); await page.goto(`${origin}/Viewings`);
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(page, 'history-mobile.png');
  await landlordPage.setViewportSize({ width: 390, height: 844 }); await landlordPage.goto(`${origin}/Viewings/${second}`);
  assert.ok(await landlordPage.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(landlordPage, 'manage-mobile.png');
  assert.deepEqual(errors, []);
  console.log('PASS: tenant viewing request and history, SAST forms, landlord confirmation/decline/completion, conflict rejection, cancellation, private notifications/read ownership, CSRF, escaped text, published-listing links, desktop/mobile.');
} catch (error) { await screenshot(page, 'failure.png').catch(() => {}); console.log('FAIL:', error.stack || error.message); process.exitCode = 1; }
finally { await browser.close(); }
