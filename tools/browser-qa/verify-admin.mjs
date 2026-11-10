import { chromium } from 'playwright-core';
import { mkdir } from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
import assert from 'node:assert/strict';

const origin = process.env.KHAYAMAP_QA_URL || 'https://localhost:5872';
const apiOrigin = process.env.KHAYAMAP_QA_API_URL || 'https://localhost:5881';
const database = process.env.KHAYAMAP_QA_DATABASE;
assert.match(database || '', /^KhayaMap_Test_Admin_[a-f0-9]{32}$/);
const artifacts = new URL('../../artifacts/phase-9/', import.meta.url); await mkdir(artifacts, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const contexts = await Promise.all([1, 2, 3, 4].map(() => browser.newContext({ viewport: { width: 1440, height: 1000 } })));
const [adminPage, llPage, tenantPage, apiPage] = await Promise.all(contexts.map(c => c.newPage()));
await apiPage.goto(`${apiOrigin}/api/v1/health`);
const errors = []; for (const page of [adminPage, llPage, tenantPage]) page.on('pageerror', e => errors.push(e.message));
const stamp = Date.now(), password = 'Browser-Only-Password42!';
const adminEmail = `admin-${stamp}@example.invalid`, landlordEmail = `ll-${stamp}@example.invalid`, tenantEmail = `tenant-${stamp}@example.invalid`;
const title = `Admin browser fixture ${stamp} - not a real listing`;
const reason = 'Independently reviewed this isolated fixture and recorded the administrative outcome.';
async function api(path, method = 'GET', body, token) {
  return apiPage.evaluate(async ({ path, method, body, token }) => {
    const response = await fetch(`/api/v1/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, ...(body ? { body: JSON.stringify(body) } : {}) });
    const text = await response.text(); return { status: response.status, body: text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : null };
  }, { path, method, body, token });
}
async function token(email) { const result = await api('auth/login', 'POST', { email, password }); assert.equal(result.status, 200); return result.body.accessToken; }
async function signIn(page, email) {
  if (!page.url().includes('/Account/Login')) await page.goto(`${origin}/Account/Login`);
  await page.getByLabel('Email address', { exact: true }).fill(email); await page.getByLabel('Password', { exact: true }).fill(password);
  await Promise.all([page.waitForNavigation(), page.getByRole('button', { name: 'Sign in', exact: false }).click()]);
}
async function submit(page, name) { await Promise.all([page.waitForNavigation(), page.getByRole('button', { name, exact: false }).click()]); }
async function screenshot(page, name) { await page.screenshot({ path: new URL(name, artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true }); }
async function imageFixture() {
  const data = await apiPage.evaluate(() => { const c = document.createElement('canvas'); c.width = 640; c.height = 360; const ctx = c.getContext('2d'); ctx.fillStyle = '#006f62'; ctx.fillRect(0, 0, 640, 360); ctx.fillStyle = 'white'; ctx.font = '24px sans-serif'; ctx.fillText('ISOLATED ADMIN QA - not a property photo', 20, 180); return c.toDataURL('image/png').split(',')[1]; });
  return { name: 'fixture.png', mimeType: 'image/png', buffer: Buffer.from(data, 'base64') };
}
async function listingDecision(id, decision) {
  await adminPage.goto(`${origin}/Admin/Properties/${id}`);
  await adminPage.getByLabel('Decision', { exact: true }).selectOption(decision); await adminPage.getByLabel('Decision reason', { exact: true }).fill(reason);
  await submit(adminPage, 'Record listing decision'); assert.match(await adminPage.locator('main').innerText(), /change was recorded/);
}
try {
  const document = await apiPage.evaluate(() => fetch('/swagger/v1/swagger.json').then(r => r.json()));
  assert.match(document.paths['/api/v1/admin/dashboard'].get.description, /Administrator/);
  assert.deepEqual(document.paths['/api/v1/admin/properties/{id}/moderation'].patch.security, [{ Bearer: [] }]);
  for (const [email, accountType] of [[adminEmail, 0], [landlordEmail, 1], [tenantEmail, 0]])
    assert.equal((await api('auth/register', 'POST', { email, password, firstName: 'Lerato', lastName: 'AdminQA', accountType })).status, 201);
  // Bootstrap only this generated test database. All listing publication uses the real admin workflow.
  execFileSync('sqlcmd', ['-S', 'lpc:.\\SQLEXPRESS', '-E', '-I', '-b', '-d', database, '-Q', `SET NOCOUNT ON;
    DECLARE @admin nvarchar(450)=(SELECT Id FROM AspNetUsers WHERE NormalizedEmail=UPPER('${adminEmail}'));
    DELETE FROM AspNetUserRoles WHERE UserId=@admin;
    INSERT INTO AspNetUserRoles(UserId,RoleId) SELECT @admin,Id FROM AspNetRoles WHERE Name=N'Administrator';`], { encoding: 'utf8' });
  const at = await token(adminEmail), ll = await token(landlordEmail), tenant = await token(tenantEmail);
  for (const path of ['admin/dashboard', 'admin/properties', 'admin/verifications', 'admin/reports', 'admin/users', 'admin/audit', 'admin/references/Amenity']) {
    assert.equal((await api(path)).status, 401); assert.equal((await api(path, 'GET', undefined, tenant)).status, 403);
  }
  await adminPage.goto(`${origin}/Admin`); assert.match(adminPage.url(), /Account\/Login/); await signIn(adminPage, adminEmail);
  assert.equal(new URL(adminPage.url()).pathname, '/Admin');
  assert.match(await adminPage.locator('main').innerText(), /A clearer picture/);
  await screenshot(adminPage, 'dashboard-desktop.png');

  let created = await api('properties', 'POST', { title, description: 'A clear isolated fixture used to test actual administrative approval.', version: 'new' }, ll);
  assert.equal(created.status, 201); const id = created.body.propertyId;
  let property = (await api(`properties/${id}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`properties/${id}/location`, 'PUT', { version: property.info.version, addressLine1: 'PRIVATE ADMIN BROWSER ADDRESS', localityText: 'Admin browser test area', latitude: -29.853456, longitude: 30.987654 }, ll)).status, 204);
  property = (await api(`properties/${id}`, 'GET', undefined, ll)).body;
  const unitResult = await api(`properties/${id}/units`, 'POST', { version: property.info.version, unitName: 'Admin browser cottage', description: 'Only an isolated administrative browser fixture unit.', accommodationTypeId: 1, monthlyRent: 2500, depositAmount: 2500, additionalMonthlyCharges: 100, bedrooms: 1, bathrooms: 1, maximumOccupants: 1, isAvailable: true }, ll);
  assert.equal(unitResult.status, 200); const unitId = unitResult.body.unitId;
  await signIn(llPage, landlordEmail); await llPage.goto(`${origin}/Landlord/Properties/${id}?step=6`);
  const fixture = await imageFixture(); await llPage.locator('input[name="files"]').setInputFiles(fixture); await submit(llPage, 'Upload photos');
  await llPage.goto(`${origin}/Landlord/Properties/${id}?step=7`); await submit(llPage, 'Submit for approval');
  assert.equal((await api(`listings/${id}`)).status, 404);
  assert.equal((await api(`admin/properties/${id}/review`, 'GET', undefined, ll)).status, 403);
  property = (await api(`properties/${id}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`properties/${id}/location`, 'PUT', { ...property.location }, ll)).status, 409);
  await adminPage.goto(`${origin}/Admin/Properties?status=PendingApproval`);
  await adminPage.getByRole('link', { name: 'Review property', exact: true }).click();
  assert.match(await adminPage.locator('main').innerText(), /PRIVATE ADMIN BROWSER ADDRESS/);
  const csrf = await adminPage.evaluate(id => fetch(`/Admin/Properties/${id}/Moderate`, { method: 'POST' }).then(r => r.status), id); assert.equal(csrf, 400);
  await listingDecision(id, 'ReturnToDraft');
  await adminPage.goto(`${origin}/Admin/Editor/Properties/${id}?step=1`);
  await adminPage.getByLabel('Property title', { exact: true }).fill(title + ' corrected'); await submit(adminPage, 'Save & continue');
  await adminPage.getByLabel('Private street address', { exact: true }).fill('PRIVATE ADMIN CORRECTED ADDRESS'); await submit(adminPage, 'Save location & continue');
  await adminPage.goto(`${origin}/Admin/Editor/Properties/${id}?step=6`);
  await adminPage.locator('input[name="files"]').setInputFiles(fixture); await submit(adminPage, 'Upload photos');
  property = (await api(`properties/${id}`, 'GET', undefined, ll)).body;
  assert.equal((await api(`properties/${id}/submit`, 'POST', { version: property.info.version }, ll)).status, 204);
  const stale = (await api(`admin/properties/${id}/review`, 'GET', undefined, at)).body.property.info.version;
  await listingDecision(id, 'Approve');
  let published = (await api(`listings/${id}`)).body; assert.equal(published.availableUnitCount, 1); assert.equal(published.isDemonstration, false);
  assert.ok(!JSON.stringify(published).includes('PRIVATE ADMIN CORRECTED ADDRESS'));
  assert.equal((await api(`admin/properties/${id}/moderation`, 'PATCH', { version: stale, decision: 3, reason }, at)).status, 409);
  assert.equal((await api(`properties/${id}`, 'GET', undefined, at)).status, 403);
  await screenshot(adminPage, 'approved-property-desktop.png');

  const profile = (await api('auth/me', 'GET', undefined, ll)).body;
  assert.equal((await api('auth/me', 'PUT', { firstName: 'Lerato', lastName: 'AdminQA', version: profile.version, landlordVersion: profile.landlord.version, landlordDisplayName: profile.landlord.displayName, landlordContactPhone: '0710000000', landlordDescription: 'An isolated landlord requesting independent fixture verification.' }, ll)).status, 204);
  await llPage.goto(`${origin}/Landlord/Verification`); await submit(llPage, 'Request landlord verification');
  assert.equal((await api('landlord/verification', 'GET', undefined, ll)).body.status, 'Pending');
  let verification = (await api('admin/verifications', 'GET', undefined, at)).body.items[0];
  assert.equal((await api(`admin/verifications/${verification.id}`, 'PATCH', { version: verification.version, decision: 1, reason }, at)).status, 409);
  await adminPage.goto(`${origin}/Admin/Verifications?status=Pending`);
  await adminPage.getByLabel('Verification decision', { exact: true }).selectOption('Approve');
  await adminPage.getByRole('checkbox', { name: 'I independently checked', exact: false }).check();
  await adminPage.getByLabel('Verification reason', { exact: true }).fill(reason); await submit(adminPage, 'Record verification decision');
  assert.equal((await api(`listings/${id}`)).body.landlord.isVerified, true);

  await signIn(tenantPage, tenantEmail); await tenantPage.goto(`${origin}/Community/Properties/${id}/Report`);
  await tenantPage.getByLabel('Reason', { exact: true }).selectOption('1'); await tenantPage.getByLabel('What happened?', { exact: true }).fill('PRIVATE REPORT FIXTURE: the price needs independent confirmation.');
  await submit(tenantPage, 'Send private report');
  let report = (await api('admin/reports', 'GET', undefined, at)).body.items[0];
  await adminPage.goto(`${origin}/Admin/Reports?status=Pending`);
  await adminPage.getByLabel('Report decision', { exact: true }).selectOption('Investigate'); await adminPage.getByLabel('Investigation outcome or reason', { exact: true }).fill(reason); await submit(adminPage, 'Record report decision');
  report = (await api('admin/reports', 'GET', undefined, at)).body.items[0]; assert.equal(report.status, 'Investigating');
  await adminPage.getByLabel('Report decision', { exact: true }).selectOption('Resolve'); await adminPage.getByLabel('Investigation outcome or reason', { exact: true }).fill(reason); await submit(adminPage, 'Record report decision');
  assert.equal((await api('community/activity?kind=Report', 'GET', undefined, tenant)).body.items[0].status, 'Resolved');
  assert.equal((await api(`listings/${id}`)).status, 200);
  assert.equal((await api('admin/reports', 'GET', undefined, ll)).status, 403);

  await adminPage.goto(`${origin}/Admin/References/Municipality`);
  const createReference = adminPage.locator('form.viewing-panel').first();
  await createReference.getByLabel('Name', { exact: true }).fill(`QA municipality ${stamp}`);
  await createReference.getByLabel('Province', { exact: true }).selectOption('1');
  await Promise.all([adminPage.waitForNavigation(), createReference.getByRole('button', { name: 'Create reference entry', exact: true }).click()]);
  assert.equal((await api(`admin/references/Municipality?search=${encodeURIComponent(`QA municipality ${stamp}`)}`, 'GET', undefined, at)).body.totalCount, 1);
  const owners = (await api('admin/options', 'GET', undefined, at)).body.landlords;
  await adminPage.goto(`${origin}/Admin/Create`);
  await adminPage.getByLabel('Owning landlord', { exact: true }).selectOption(String(owners.find(x => x.name.includes(landlordEmail)).id));
  await adminPage.getByLabel('Property title', { exact: true }).fill(`Admin-created draft ${stamp}`);
  await adminPage.getByLabel('Property description', { exact: true }).fill('A private draft created by an administrator for the selected landlord.');
  await submit(adminPage, 'Create private property draft'); assert.match(new URL(adminPage.url()).pathname, /Admin\/Editor\/Properties/);

  await adminPage.goto(`${origin}/Admin/Users?search=${encodeURIComponent(landlordEmail)}`);
  await adminPage.getByLabel('Account moderation reason', { exact: true }).fill(reason); await submit(adminPage, 'Suspend account access');
  assert.equal((await api('auth/me', 'GET', undefined, ll)).status, 401); assert.equal((await api(`listings/${id}`)).status, 404);
  await adminPage.goto(`${origin}/Admin/Users?search=${encodeURIComponent(landlordEmail)}`);
  await adminPage.getByLabel('Account moderation reason', { exact: true }).fill(reason); await submit(adminPage, 'Restore account access');
  assert.equal((await api(`listings/${id}`)).status, 404);
  await adminPage.goto(`${origin}/Admin/Audit?search=ListingModerated`);
  assert.match(await adminPage.locator('main').innerText(), /ListingModerated/); await screenshot(adminPage, 'audit-desktop.png');
  const state = (await api('admin/dashboard', 'GET', undefined, at)).body;
  assert.equal(state.publishedListings, 0); assert.equal(state.pendingVerifications, 0); assert.equal(state.openReports, 0);
  await adminPage.setViewportSize({ width: 390, height: 844 }); await adminPage.goto(`${origin}/Admin`);
  assert.ok(await adminPage.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(adminPage, 'dashboard-mobile.png');
  await adminPage.goto(`${origin}/Admin/Properties/${id}`); assert.ok(await adminPage.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(adminPage, 'property-mobile.png');
  assert.deepEqual(errors, []);
  console.log('PASS: admin-only Swagger/API/MVC access, actual landlord submission and admin publication, shared admin location/photo editor, stale decisions/CSRF, independent verification and public badge, private report investigation/resolution, reference creation, admin-created landlord draft, session revocation/listing suspension, restore without republishing, audit/statistics and responsive layouts.');
} catch (error) { await screenshot(adminPage, 'failure.png').catch(() => {}); console.log('FAIL:', error.stack || error.message); process.exitCode = 1; }
finally { await browser.close(); }
