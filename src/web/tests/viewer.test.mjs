import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { access, readFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { chromium } from 'playwright-core';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const executable = process.env.SQL_EXPLORER_EXE ?? join(root, 'artifacts', 'windows-x64', 'SQLExplorer.exe');
const preview = join(root, 'artifacts', 'viewer-preview.png');

function waitForUrl(server) {
  return new Promise((resolve, reject) => {
    let output = '';
    const timer = setTimeout(() => reject(new Error(`SQL Explorer startup timed out. ${output}`)), 20_000);
    server.stdout.on('data', chunk => {
      output += chunk;
      const match = /SQL Explorer is ready at (http:\/\/127\.0\.0\.1:\d+)\s/.exec(output);
      if (match) {
        clearTimeout(timer);
        resolve(match[1]);
      }
    });
    server.on('error', error => { clearTimeout(timer); reject(error); });
    server.on('exit', code => { clearTimeout(timer); reject(new Error(`SQL Explorer exited (${code}). ${output}`)); });
    server.stderr.on('data', chunk => { output += chunk; });
  });
}

test('the packaged viewer opens SQL locally, renders flow, and links source evidence', { timeout: 90_000 }, async t => {
  const runtime = JSON.parse(await readFile(join(dirname(executable), 'SQLExplorer.runtimeconfig.json'), 'utf8'));
  assert.ok(runtime.runtimeOptions.includedFrameworks.some(framework => framework.name === 'Microsoft.AspNetCore.App'));
  const unavailableRuntime = join(root, 'artifacts', 'unavailable-runtime');
  const server = spawn(executable, ['--no-browser'], {
    cwd: root,
    windowsHide: true,
    env: { ...process.env, DOTNET_ROOT: unavailableRuntime, DOTNET_ROOT_X64: unavailableRuntime, DOTNET_MULTILEVEL_LOOKUP: '0' },
  });
  t.after(() => server.kill());
  const url = await waitForUrl(server);
  const browser = await chromium.launch({
    ...(process.env.SQL_EXPLORER_BROWSER ? { executablePath: process.env.SQL_EXPLORER_BROWSER } : { channel: 'chrome' }),
    headless: true,
    args: ['--disable-background-networking', '--disable-component-update', '--disable-sync'],
  });
  t.after(() => browser.close());
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, serviceWorkers: 'block' });
  const externalRequests = [];
  await context.route('**/*', route => {
    const request = route.request().url();
    if (new URL(request).origin === url) return route.continue();
    externalRequests.push(request);
    return route.abort();
  });
  const page = await context.newPage();
  const pageErrors = [];
  page.on('pageerror', error => pageErrors.push(error.message));
  await page.goto(url);
  await page.getByRole('heading', { name: 'simple-v2.sql', exact: true }).waitFor();
  await page.getByLabel('#Work, Temp table', { exact: true }).waitFor();
  assert.equal(await page.getByLabel('dbo.MaterialText, Source table', { exact: true }).count(), 1);
  const inspector = page.getByRole('complementary', { name: 'Inspector' });
  await inspector.getByText('LEFT JOIN', { exact: true }).waitFor();
  await inspector.getByText('WHERE', { exact: true }).click();
  await page.screenshot({ path: preview, animations: 'disabled' });
  await page.getByLabel('#Work, Temp table', { exact: true }).click();
  await inspector.getByRole('heading', { name: '#Work', exact: true }).waitFor();
  await inspector.getByRole('button', { name: 'View SQL' }).click();
  await page.locator('.monaco-editor').waitFor();
  await page.locator('.source-highlight-line').first().waitFor();

  const loader = page.getByLabel('SQL file', { exact: true });
  await loader.setInputFiles(join(root, 'tests', 'fixtures', 'public', 'simple-v1.sql'));
  await page.getByRole('heading', { name: 'simple-v1.sql', exact: true }).waitFor();
  await page.getByLabel('dbo.Result, Target table', { exact: true }).waitFor();
  assert.equal(await page.getByLabel('dbo.MaterialText, Source table', { exact: true }).count(), 0);

  const privateName = '01_PTPPM11_FLTASKL_TRANSFORM.sql';
  const privatePath = join(root, 'tests', 'fixtures', 'private', 'PTPPM11', privateName);
  if (await access(privatePath).then(() => true, () => false)) {
    await loader.setInputFiles(privatePath);
    await page.getByRole('heading', { name: privateName, exact: true }).waitFor();
    await page.getByLabel('Packages, CTE', { exact: true }).waitFor();
    await page.getByLabel('Find a statement or table').fill('#Service');
    await page.getByRole('button', { name: '#Service TABLE', exact: true }).click();
    await inspector.getByRole('heading', { name: '#Service', exact: true }).waitFor();
    const writes = inspector.locator('section').filter({ has: page.getByRole('heading', { name: 'Writes', exact: true }) });
    assert.equal(await writes.getByRole('button').count(), 2);
  } else {
    t.diagnostic('Private fixture absent. Its browser checks were skipped.');
  }

  const invalid = Buffer.concat([Buffer.from([0xFF, 0xFE]), Buffer.from('SELECT 1;\r\nSELECT (4 + );', 'utf16le')]);
  await loader.setInputFiles({ name: 'invalid.sql', mimeType: 'text/plain', buffer: invalid });
  await page.getByRole('heading', { name: 'invalid.sql', exact: true }).waitFor();
  const diagnostic = page.getByRole('button', { name: /SQL\d+ · L2:13/ });
  await diagnostic.waitFor();
  await diagnostic.click();
  await page.locator('.source-highlight-line').first().waitFor();

  await page.setViewportSize({ width: 390, height: 844 });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth), false);
  assert.deepEqual(externalRequests, []);
  assert.deepEqual(pageErrors, []);
});
