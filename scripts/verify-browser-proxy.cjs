const assert = require('node:assert/strict');
const fs = require('node:fs');
const http = require('node:http');
const https = require('node:https');
const { chromium } = require(process.env.RUNNER_TEMP + '/stockpilot-browser/node_modules/playwright');

async function verify() {
  const proxy = https.createServer({
    key: fs.readFileSync(process.env.STOCKPILOT_TEST_KEY),
    cert: fs.readFileSync(process.env.STOCKPILOT_TEST_CERT),
  }, (request, response) => {
    const upstream = http.request({
      hostname: '127.0.0.1',
      port: 5045,
      path: request.url,
      method: request.method,
      headers: { ...request.headers, host: '127.0.0.1:5045' },
    }, received => {
      response.writeHead(received.statusCode, received.headers);
      received.pipe(response);
    });
    upstream.on('error', () => response.writeHead(502).end());
    request.pipe(upstream);
  });

  await new Promise(resolve => proxy.listen(5511, resolve));
  try {
    const browser = await chromium.launch();
    try {
      const context = await browser.newContext({ ignoreHTTPSErrors: true });
      const page = await context.newPage();
      await page.goto('https://localhost:5511/');
      await page.getByLabel('Username').fill(process.env.Bootstrap__Login);
      await page.getByLabel('Password').fill(process.env.Bootstrap__Password);
      await page.getByRole('button', { name: 'Sign in' }).click();
      await page.getByRole('heading', { name: 'StockPilot Dashboard' }).waitFor();
      const cookie = (await context.cookies('https://localhost:5511/api')).find(item => item.name === 'stockpilot_session');
      assert(cookie?.secure && cookie.httpOnly && cookie.sameSite === 'Strict');
      await page.reload();
      await page.getByRole('heading', { name: 'StockPilot Dashboard' }).waitFor();
      await page.getByRole('heading', { name: 'Low stock', exact: true }).waitFor();
      console.log('Browser verified login, secure session cookie, and authenticated reload through the HTTPS proxy.');
    } finally {
      await browser.close();
    }
  } finally {
    proxy.close();
  }
}

verify().catch(error => { console.error(error.message); process.exitCode = 1; });
