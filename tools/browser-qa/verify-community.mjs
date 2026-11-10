import { chromium } from 'playwright-core';
import { mkdir } from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
import assert from 'node:assert/strict';

const origin = process.env.KHAYAMAP_QA_URL || 'https://localhost:5772';
const apiOrigin = process.env.KHAYAMAP_QA_API_URL || 'https://localhost:5781';
const database = process.env.KHAYAMAP_QA_DATABASE;
assert.match(database || '', /^KhayaMap_Test_Community_[a-f0-9]{32}$/);
const artifacts = new URL('../../artifacts/phase-8/', import.meta.url);
await mkdir(artifacts, { recursive: true });
const browser = await chromium.launch({ channel: 'chrome', headless: true });
const contexts = await Promise.all([1, 2, 3, 4].map(() => browser.newContext({ viewport: { width: 1440, height: 1000 } })));
const [page, llPage, adminPage, apiPage] = await Promise.all(contexts.map(c => c.newPage()));
const errors = [];
for (const p of [page, llPage, adminPage]) p.on('pageerror', e => errors.push(e.message));
await apiPage.goto(`${apiOrigin}/api/v1/health`);
const stamp = Date.now();
const tenant = `ct-${stamp}@example.invalid`, landlord = `cl-${stamp}@example.invalid`, admin = `ca-${stamp}@example.invalid`;
const otherTenant = `co-${stamp}@example.invalid`, otherLandlord = `cx-${stamp}@example.invalid`;
const password = 'Browser-Only-Password42!';
async function api(path, method = 'GET', body, token) {
  return apiPage.evaluate(async ({ path, method, body, token }) => {
    const response = await fetch(`/api/v1/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, ...(body ? { body: JSON.stringify(body) } : {}) });
    const text = await response.text();
    return { status: response.status, body: text && response.headers.get('content-type')?.includes('json') ? JSON.parse(text) : null };
  }, { path, method, body, token });
}
async function token(email) { const response = await api('auth/login', 'POST', { email, password }); assert.equal(response.status, 200); return response.body.accessToken; }
async function signIn(p, email) {
  if (!p.url().includes('/Account/Login')) await p.goto(`${origin}/Account/Login`);
  await p.getByLabel('Email address', { exact: true }).fill(email); await p.getByLabel('Password', { exact: true }).fill(password);
  await Promise.all([p.waitForNavigation(), p.getByRole('button', { name: 'Sign in', exact: false }).click()]);
}
async function submit(p, name) { await Promise.all([p.waitForNavigation(), p.getByRole('button', { name, exact: true }).click()]); }
async function screenshot(p, name) { await p.screenshot({ path: new URL(name, artifacts).pathname.replace(/^\/(.:)/, '$1'), fullPage: true }); }
async function moderate(kind, id, decision, status = 'Pending') {
  await adminPage.goto(`${origin}/Community/Moderation?kind=${kind}&status=${status}`);
  const card = adminPage.locator(`[data-community-id="${id}"]`);
  await card.getByLabel('Decision', { exact: true }).selectOption(decision);
  await card.getByLabel('Moderation reason', { exact: true }).fill('Checked the contribution for relevance and private information.');
  await Promise.all([adminPage.waitForNavigation(), card.getByRole('button', { name: 'Record moderation decision', exact: true }).click()]);
  assert.match(await adminPage.locator('main').innerText(), /moderation decision was recorded/);
}

try {
  const specification = await apiPage.evaluate(() => fetch('/swagger/v1/swagger.json').then(r => r.json()));
  assert.deepEqual(specification.paths['/api/v1/favourites'].get.security, [{ Bearer: [] }]);
  assert.equal(specification.paths['/api/v1/community/properties/{propertyId}/questions'].get.security?.length || 0, 0);
  assert.deepEqual(specification.paths['/api/v1/community/properties/{propertyId}/questions'].post.security, [{ Bearer: [] }]);
  assert.match(specification.paths['/api/v1/community/moderation'].get.description, /Administrator/);
  for (const [email, accountType] of [[tenant, 0], [landlord, 1], [admin, 0], [otherTenant, 0], [otherLandlord, 1]])
    assert.equal((await api('auth/register', 'POST', { email, password, firstName: 'Lerato', lastName: 'Community', accountType })).status, 201);
  // Only this regex-validated, generated database receives a fixture moderator and synthetic published listing.
  execFileSync('sqlcmd', ['-S', 'lpc:.\\SQLEXPRESS', '-E', '-I', '-b', '-d', database, '-Q', `SET NOCOUNT ON;
    INSERT INTO AspNetUserRoles(UserId,RoleId) SELECT u.Id,r.Id FROM AspNetUsers u CROSS JOIN AspNetRoles r WHERE u.NormalizedEmail=UPPER('${admin}') AND r.Name=N'Administrator';
    DECLARE @landlord bigint=(SELECT l.Id FROM LandlordProfiles l JOIN AspNetUsers u ON l.UserId=u.Id WHERE u.NormalizedEmail=UPPER('${landlord}'));
    DECLARE @tenant nvarchar(450)=(SELECT Id FROM AspNetUsers WHERE NormalizedEmail=UPPER('${tenant}'));
    INSERT INTO Addresses(AddressLine1,LocalityText,Latitude,Longitude,LocationAccuracy) VALUES(N'PRIVATE COMMUNITY FIXTURE ADDRESS',N'Community browser test area',-29.853456,30.987654,1);
    DECLARE @address bigint=SCOPE_IDENTITY();
    INSERT INTO Properties(LandlordProfileId,AddressId,Title,Description,Status,PublicLocationVisibility,PublicLatitude,PublicLongitude,IsDemonstration,PublishedAt)
      VALUES(@landlord,@address,N'Community browser fixture - not a real listing',N'Only an isolated community verification fixture.',2,0,-29.85,30.99,0,SYSUTCDATETIME());
    DECLARE @property bigint=SCOPE_IDENTITY(),@type bigint=(SELECT TOP(1) Id FROM AccommodationTypes WHERE IsActive=1 ORDER BY Id);
    INSERT INTO RentalUnits(PropertyId,AccommodationTypeId,UnitName,Description,MonthlyRent,DepositAmount,AdditionalMonthlyCharges,Bedrooms,Bathrooms,MaximumOccupants,IsFurnished,IsAvailable,Status)
      VALUES(@property,@type,N'Community test cottage',N'Isolated test unit',2500,2500,100,1,1,1,0,1,1);
    DECLARE @unit bigint=SCOPE_IDENTITY();
    INSERT INTO ViewingRequests(RentalUnitId,TenantUserId,PreferredStartTime,PreferredEndTime,Status,ConfirmedStartTime,ConfirmedEndTime)
      VALUES(@unit,@tenant,DATEADD(hour,-25,SYSUTCDATETIME()),DATEADD(hour,-24,SYSUTCDATETIME()),4,DATEADD(hour,-25,SYSUTCDATETIME()),DATEADD(hour,-24,SYSUTCDATETIME())),
      (@unit,@tenant,DATEADD(hour,-49,SYSUTCDATETIME()),DATEADD(hour,-48,SYSUTCDATETIME()),4,DATEADD(hour,-49,SYSUTCDATETIME()),DATEADD(hour,-48,SYSUTCDATETIME())),
      (@unit,@tenant,DATEADD(day,1,SYSUTCDATETIME()),DATEADD(hour,25,SYSUTCDATETIME()),0,NULL,NULL);`], { encoding: 'utf8' });
  const ta = await token(tenant), ll = await token(landlord), moderator = await token(admin), foreign = await token(otherTenant), foreignLL = await token(otherLandlord);
  const propertyId = (await api('properties/mine', 'GET', undefined, ll)).body.items[0].id;
  const unitId = (await api(`properties/${propertyId}`, 'GET', undefined, ll)).body.units[0].id;
  assert.equal((await api('favourites')).status, 401);
  assert.equal((await api(`favourites/units/${unitId}`, 'PUT', undefined, ll)).status, 403);
  assert.equal((await api(`community/properties/${propertyId}/reports`, 'POST', { reason: 0, description: 'Anonymous reports require a supported reporting flow.' })).status, 401);
  await page.goto(`${origin}/Properties/${propertyId}`);
  await page.getByRole('link', { name: 'Sign in to save this unit', exact: true }).click(); await signIn(page, tenant);
  assert.equal(new URL(page.url()).pathname, `/Properties/${propertyId}`);
  await submit(page, 'Save unit to favourites');
  assert.match(await page.locator('main').innerText(), /Community test cottage/);
  assert.equal((await api(`favourites/units/${unitId}`, 'PUT', undefined, ta)).status, 204);
  assert.equal((await api('favourites', 'GET', undefined, ta)).body.totalCount, 1);
  assert.equal((await api(`favourites/units/${unitId}`, 'DELETE', undefined, foreign)).status, 204);
  assert.equal((await api('favourites', 'GET', undefined, ta)).body.totalCount, 1);
  const csrf = await page.evaluate(unitId => fetch(`/Community/Favourites/${unitId}/Remove`, { method: 'POST' }).then(r => r.status), unitId); assert.equal(csrf, 400);
  await screenshot(page, 'saved-desktop.png');

  await page.goto(`${origin}/Community/Properties/${propertyId}/Question`);
  await page.getByLabel('Your question', { exact: true }).fill('Is fibre included? <script>window.communityXss = true</script>');
  await submit(page, 'Submit question for moderation'); assert.match(await page.locator('main').innerText(), /not public yet/);
  const question = (await api('community/activity?kind=Question', 'GET', undefined, ta)).body.items[0].id;
  assert.equal((await api(`community/properties/${propertyId}/questions`)).body.totalCount, 0);
  assert.equal((await api('community/landlord?kind=Question', 'GET', undefined, ll)).body.totalCount, 0);
  assert.equal((await api('community/moderation', 'GET', undefined, ta)).status, 403);
  await signIn(adminPage, admin); await moderate('Question', question, 'Approve');
  assert.equal((await api(`community/properties/${propertyId}/questions`)).body.totalCount, 1);
  await signIn(llPage, landlord); await llPage.goto(`${origin}/Community/Landlord`);
  await llPage.getByLabel('Your public response', { exact: true }).fill('Fibre is available; ask about the current package before signing.');
  await submit(llPage, 'Submit response for moderation');
  assert.equal((await api(`community/properties/${propertyId}/questions`)).body.items[0].answer, null);
  assert.equal((await api(`community/questions/${question}/answer`, 'POST', { text: 'A reply from a different landlord.' }, foreignLL)).status, 404);
  const answer = (await api('community/moderation?kind=Answer', 'GET', undefined, moderator)).body.items[0].id;
  await moderate('Answer', answer, 'Approve');
  await page.goto(`${origin}/Properties/${propertyId}`);
  assert.match(await page.locator('#questions').innerText(), /Fibre is available/); assert.equal(await page.evaluate(() => window.communityXss), undefined);
  assert.ok(!(await page.locator('main').innerText()).includes('PRIVATE COMMUNITY FIXTURE ADDRESS'));
  await screenshot(page, 'public-questions-desktop.png');

  const eligible = (await api('community/reviews/eligible', 'GET', undefined, ta)).body.items;
  assert.equal(eligible.length, 2);
  const viewing = eligible[0].viewingId;
  assert.equal((await api(`community/reviews/eligible?viewingId=${viewing}`, 'GET', undefined, foreign)).body.totalCount, 0);
  const pending = (await api('viewings/mine?status=Pending', 'GET', undefined, ta)).body.items[0].id;
  assert.equal((await api('community/reviews', 'POST', { viewingRequestId: pending, rating: 5, comment: 'A pending request is not eligible for review.' }, ta)).status, 404);
  await page.goto(`${origin}/Community/Reviews/${viewing}`);
  await page.getByLabel('Rating', { exact: true }).selectOption('4');
  await page.getByLabel('Your viewing review', { exact: true }).fill('A useful viewing with clear costs. <script>window.communityXss = true</script>');
  await submit(page, 'Submit review for moderation'); assert.match(await page.locator('main').innerText(), /not public yet/);
  const review = (await api('community/activity?kind=Review', 'GET', undefined, ta)).body.items[0].id;
  assert.equal((await api('community/reviews', 'POST', { viewingRequestId: viewing, rating: 4, comment: 'Another review for the same completed viewing.' }, ta)).status, 409);
  assert.equal((await api(`listings/${propertyId}`)).body.reviewCount, 0);
  const staleVersion = (await api('community/moderation?kind=Review', 'GET', undefined, moderator)).body.items[0].version;
  await moderate('Review', review, 'Approve');
  assert.equal((await api(`community/moderation/Review/${review}`, 'PATCH', { version: staleVersion, decision: 3, reason: 'An outdated decision must not be saved.' }, moderator)).status, 409);
  let details = (await api(`listings/${propertyId}`)).body; assert.equal(details.reviewCount, 1); assert.equal(details.averageRating, 4);
  let search = (await api('listings?Location=Community%20browser%20test%20area&MinimumRating=4')).body;
  assert.equal(search.totalCount, 1); assert.equal(search.items[0].averageRating, 4); assert.equal(search.markers.length, 1);
  assert.equal((await api('listings?Location=Community%20browser%20test%20area&MinimumRating=5')).body.totalCount, 0);
  await llPage.goto(`${origin}/Community/Landlord?kind=Review`);
  await llPage.getByLabel('Your public response', { exact: true }).fill('Thank you for attending and sharing your viewing experience.');
  await submit(llPage, 'Submit response for moderation');
  const response = (await api('community/moderation?kind=ReviewResponse', 'GET', undefined, moderator)).body.items[0].id;
  await moderate('ReviewResponse', response, 'Approve');
  assert.ok((await api(`listings/${propertyId}`)).body.reviews[0].landlordResponse);
  await moderate('Review', review, 'Hide', 'Approved');
  assert.equal((await api(`listings/${propertyId}`)).body.reviewCount, 0);
  await moderate('Review', review, 'Approve', 'Hidden');
  await page.goto(`${origin}/Properties/${propertyId}`);
  assert.match(await page.locator('#reviews').innerText(), /Landlord's response/); assert.equal(await page.evaluate(() => window.communityXss), undefined);

  await page.goto(`${origin}/Community/Properties/${propertyId}/Report`);
  await page.getByLabel('Reason', { exact: true }).selectOption('3');
  await page.getByLabel('What happened?', { exact: true }).fill('PRIVATE REPORT FIXTURE: someone requested an advance viewing fee.');
  await submit(page, 'Send private report'); assert.match(await page.locator('main').innerText(), /private report was recorded/);
  assert.equal((await api('community/activity?kind=Report', 'GET', undefined, foreign)).body.totalCount, 0);
  assert.equal((await api(`community/properties/${propertyId}/reports`, 'POST', { reason: 3, description: 'A duplicate report for the same listing.' }, ta)).status, 409);
  assert.ok(!JSON.stringify((await api(`listings/${propertyId}`)).body).includes('PRIVATE REPORT FIXTURE'));
  await page.setViewportSize({ width: 390, height: 844 }); await page.goto(`${origin}/Community/Favourites`);
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(page, 'saved-mobile.png');
  await llPage.setViewportSize({ width: 390, height: 844 }); await llPage.goto(`${origin}/Community/Landlord?kind=Question`);
  assert.ok(await llPage.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(llPage, 'landlord-mobile.png');
  await adminPage.setViewportSize({ width: 390, height: 844 }); await adminPage.goto(`${origin}/Community/Moderation?kind=Review&status=Approved`);
  assert.ok(await adminPage.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); await screenshot(adminPage, 'moderation-mobile.png');
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.route('https://*.tile.openstreetmap.org/**', route => route.abort());
  await page.goto(`${origin}/Explore?Location=Community%20browser%20test%20area&MinimumRating=4`);
  await page.locator('.listing-card').first().waitFor();
  assert.match(await page.locator('.listing-card').first().innerText(), /4\.0 \/ 5/);
  assert.equal(await page.locator('.listing-save').count(), 1);
  await screenshot(page, 'discovery-rating-desktop.png');
  assert.deepEqual(errors, []);
  console.log('PASS: favourites/ownership/CSRF, completed-viewing review eligibility and uniqueness, private pending content, moderator approval/hide/reapproval, version conflicts, landlord replies, public ratings and map filters, private reports, escaped text, Swagger-backed API routes, desktop/mobile layouts.');
} catch (error) {
  await screenshot(page, 'failure.png').catch(() => {});
  console.log('FAIL:', error.stack || error.message); process.exitCode = 1;
} finally { await browser.close(); }
