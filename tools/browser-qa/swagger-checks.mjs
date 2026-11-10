import assert from 'node:assert/strict';

// Reused by the isolated viewing browser check; credentials stay in browser memory.
export async function verifySwagger(browser, apiOrigin, token) {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    const documentResponse = await page.goto(`${apiOrigin}/swagger/v1/swagger.json`);
    assert.equal(documentResponse.status(), 200);
    const document = await documentResponse.json();
    assert.equal(document.info.title, 'KhayaMap API');
    assert.equal(document.components.securitySchemes.Bearer.scheme, 'bearer');
    for (const [path, method] of [['/api/v1/auth/me', 'get'], ['/api/v1/viewings', 'post'], ['/api/v1/notifications', 'get']]) {
      const operation = document.paths[path][method];
      assert.deepEqual(operation.security, [{ Bearer: [] }]);
      assert.ok(operation.responses['401']);
      assert.ok(operation.responses['403']);
    }
    for (const path of ['/api/v1/auth/login', '/api/v1/auth/register'])
      assert.equal(document.paths[path].post.security?.length || 0, 0);
    const login = document.paths['/api/v1/auth/login'].post;
    assert.ok(login.responses['200'].content['application/json'].schema);
    assert.match(document.paths['/api/v1/viewings'].post.description, /Tenant/);

    await page.goto(`${apiOrigin}/swagger`);
    await page.getByRole('button', { name: 'Authorize', exact: true }).click();
    await page.locator('.auth-container input').fill(token);
    await page.locator('.auth-container button.authorize').click();
    await page.locator('button.btn-done').click();
    const operation = page.locator('.opblock-get').filter({ has: page.locator('.opblock-summary-path').filter({ hasText: '/api/v1/auth/me' }) });
    await operation.locator('.opblock-summary-control').click();
    await operation.getByRole('button', { name: 'Try it out', exact: true }).click();
    const responsePromise = page.waitForResponse(r => new URL(r.url()).pathname === '/api/v1/auth/me');
    await operation.getByRole('button', { name: 'Execute', exact: true }).click();
    const response = await responsePromise;
    assert.equal(response.status(), 200);
    assert.ok(await response.request().headerValue('authorization') === `Bearer ${token}`, 'Swagger did not attach the expected bearer token.');
    await page.reload();
    await page.getByRole('button', { name: 'Authorize', exact: true }).click();
    assert.equal(await page.locator('.auth-container input').inputValue(), '');
    console.log('PASS: Swagger document, public/protected operation metadata, login response schema, Authorize and authenticated Try it out; token cleared on reload.');
  } finally {
    await context.close();
  }
}
