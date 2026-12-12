import assert from 'node:assert/strict';
import { randomBytes, randomUUID } from 'node:crypto';

const base = process.env.STOCKPILOT_URL;
const { STOCKPILOT_TEST_LOGIN: login, STOCKPILOT_TEST_PASSWORD: password } = process.env;
if (!base || !login || !password || process.env.STOCKPILOT_TEST_DISPOSABLE !== 'yes') {
  throw new Error('Set the test URL and admin credentials for a disposable database and explicitly opt in.');
}
const suffix = randomUUID().slice(0, 12);

async function run(path, expected, { method = 'GET', data, cookie } = {}) {
  const response = await fetch(new URL(path, base), {
    method,
    headers: {
      ...(data === undefined ? {} : { 'Content-Type': 'application/json' }),
      ...(cookie ? { Cookie: cookie } : {}),
    },
    body: data === undefined ? undefined : JSON.stringify(data),
    signal: AbortSignal.timeout(15_000),
  });
  assert((Array.isArray(expected) ? expected : [expected]).includes(response.status),
    method + ' ' + path + ' returned HTTP ' + response.status + ', expected ' + expected);
  const rawCookie = response.headers.get('set-cookie');
  return {
    status: response.status,
    value: response.headers.get('content-type')?.includes('json') ? await response.json() : null,
    cookie: rawCookie?.split(';')[0],
    rawCookie,
  };
}

await run('/health', 200);
const web = await fetch(new URL('/', base), { signal: AbortSignal.timeout(10_000) });
assert.equal(web.status, 200);
assert.match(await web.text(), /<title>StockPilot/);
await run('/api/items', 401);
const frontend = process.env.STOCKPILOT_TEST_FRONTEND_ORIGIN;
if (frontend) {
  const preflight = await fetch(new URL('/api/session', base), {
    method: 'OPTIONS',
    headers: { Origin: frontend, 'Access-Control-Request-Method': 'POST', 'Access-Control-Request-Headers': 'content-type' },
  });
  assert.equal(preflight.headers.get('access-control-allow-origin'), frontend);
  assert.equal(preflight.headers.get('access-control-allow-credentials'), 'true');
  const crossSite = await fetch(new URL('/api/session', base), {
    method: 'POST',
    headers: { Origin: 'https://untrusted.example', 'Content-Type': 'application/json', 'Sec-Fetch-Site': 'cross-site' },
    body: '{}',
  });
  assert.equal(crossSite.status, 403);
  assert.equal(crossSite.headers.get('access-control-allow-origin'), null);
  const proxiedLogin = await fetch(new URL('/api/session', base), {
    method: 'POST',
    headers: { Origin: frontend, 'Content-Type': 'application/json', 'Sec-Fetch-Site': 'same-origin' },
    body: JSON.stringify({ login, password }),
  });
  assert.equal(proxiedLogin.status, 200);
  assert.match(proxiedLogin.headers.get('set-cookie'), /\bSecure\b/i);
}
await run('/api/session', 401, { method: 'POST', data: { login, password: randomBytes(22).toString('hex') } });
const adminSession = await run('/api/session', 200, { method: 'POST', data: { login, password } });
assert.equal(adminSession.value.role, 'Admin');
assert.match(adminSession.rawCookie, /HttpOnly/i);
assert.match(adminSession.rawCookie, /SameSite=Strict/i);
if (new URL(base).protocol === 'https:' || process.env.STOCKPILOT_EXPECT_SECURE === 'yes') assert.match(adminSession.rawCookie, /\bSecure\b/i);
const admin = adminSession.cookie;
const team = { login: 'worker-' + suffix, password: randomBytes(22).toString('base64url'), role: 'Employee' };
await run('/api/accounts', 201, { method: 'POST', data: team, cookie: admin });
const employeeSession = await run('/api/session', 200, { method: 'POST', data: team });
assert.equal(employeeSession.value.role, 'Employee');
const employee = employeeSession.cookie;
const itemBody = { sku: 'QA-' + suffix, name: 'Smoke test product', reorderPoint: 3 };
const warehouseBody = { code: 'QA-' + suffix, name: 'Smoke test warehouse' };
await run('/api/items', 403, { method: 'POST', data: itemBody, cookie: employee });
await run('/api/warehouses', 403, { method: 'POST', data: warehouseBody, cookie: employee });
await run('/api/accounts', 403, { method: 'POST', data: team, cookie: employee });
const temporary = await run('/api/items', 201, { method: 'POST', data: { ...itemBody, sku: 'DEL-' + suffix }, cookie: admin });
await run('/api/items/' + temporary.value.id, 204, { method: 'DELETE', cookie: admin });
const tempLocation = await run('/api/warehouses', 201, { method: 'POST', data: { ...warehouseBody, code: 'DEL-' + suffix }, cookie: admin });
await run('/api/warehouses/' + tempLocation.value.id, 204, { method: 'DELETE', cookie: admin });
const item = (await run('/api/items', 201, { method: 'POST', data: itemBody, cookie: admin })).value;
await run('/api/items', 409, { method: 'POST', data: itemBody, cookie: admin });
await run('/api/items/' + item.id, 200, { method: 'PUT', data: { ...itemBody, name: 'Updated smoke product' }, cookie: admin });
const items = await run('/api/items', 200, { cookie: employee });
assert(items.value.some(row => row.id === item.id && row.name === 'Updated smoke product'));
const location = (await run('/api/warehouses', 201, { method: 'POST', data: warehouseBody, cookie: admin })).value;
await run('/api/warehouses/' + location.id, 200, { method: 'PUT', data: { ...warehouseBody, name: 'Updated smoke warehouse' }, cookie: admin });
const warehouses = await run('/api/warehouses', 200, { cookie: employee });
assert(warehouses.value.some(row => row.id === location.id && row.name === 'Updated smoke warehouse'));
const move = (change, status) => run('/api/movements', status, { method: 'POST', data: { change, itemId: item.id, warehouseId: location.id }, cookie: employee });
assert.equal((await move(8, 201)).value.onHand, 8);
assert(!(await run('/api/balances?low=true', 200, { cookie: employee })).value.some(row => row.itemId === item.id));
assert.equal((await move(-5, 201)).value.onHand, 3);
await move(-4, 409);
assert((await run('/api/balances?low=true', 200, { cookie: employee })).value.some(row => row.itemId === item.id && row.onHand === 3));
const movements = (await run('/api/movements', 200, { cookie: admin })).value.filter(row => row.itemId === item.id);
assert.deepEqual(movements.map(row => [row.change, row.resultingBalance, row.login]), [[-5, 3, team.login], [8, 8, team.login]]);
if (process.env.STOCKPILOT_TEST_CONCURRENT === 'yes') {
  const results = await Promise.all([move(-2, [201, 409]), move(-2, [201, 409])]);
  assert.deepEqual(results.map(result => result.status).sort(), [201, 409]);
  const remaining = (await run('/api/balances', 200, { cookie: employee })).value
    .find(row => row.itemId === item.id && row.warehouseId === location.id);
  assert.equal(remaining.onHand, 1);
  const history = (await run('/api/movements', 200, { cookie: employee })).value
    .filter(row => row.itemId === item.id);
  assert.deepEqual(history.map(row => row.change), [-2, -5, 8]);
}
await run('/api/items/' + item.id, 409, { method: 'DELETE', cookie: admin });
await run('/api/warehouses/' + location.id, 409, { method: 'DELETE', cookie: admin });
const signedOut = await run('/api/session', 204, { method: 'DELETE', cookie: employee });
assert.match(signedOut.rawCookie, /stockpilot_session=;/);
console.log('SQL-backed smoke test passed for sign-in, roles, catalog, stock, alerts and history.');
