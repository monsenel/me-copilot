import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '..', '..');
const outputDir = path.join(repoRoot, 'docs', 'screenshots');
const baseUrl = process.env.DEMO_BASE_URL ?? 'http://127.0.0.1:5099';
const skipServer = process.env.SKIP_SERVER === '1';

function findChromiumExecutable() {
  if (process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH) {
    return process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH;
  }

  const cacheDir = path.join(os.homedir(), '.cache', 'ms-playwright');
  if (fs.existsSync(cacheDir)) {
    const candidates = fs
      .readdirSync(cacheDir)
      .filter((name) => name.startsWith('chromium-'))
      .sort()
      .reverse();

    for (const dir of candidates) {
      const linux64 = path.join(cacheDir, dir, 'chrome-linux64', 'chrome');
      if (fs.existsSync(linux64)) return linux64;
      const linux = path.join(cacheDir, dir, 'chrome-linux', 'chrome');
      if (fs.existsSync(linux)) return linux;
    }
  }

  return undefined;
}

async function waitForServer(url, timeoutMs = 45000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    try {
      const res = await fetch(url, { redirect: 'manual' });
      if (res.ok || res.status === 302) return;
    } catch {
      // Server not ready yet.
    }
    await new Promise((r) => setTimeout(r, 350));
  }
  throw new Error(`Timed out waiting for demo server at ${url}`);
}

function startDemoServer() {
  const proc = spawn(
    'dotnet',
    ['run', '--no-build', '--project', 'samples/ME.Copilot.Demo', '--urls', baseUrl],
    {
      cwd: repoRoot,
      env: {
        ...process.env,
        ASPNETCORE_ENVIRONMENT: 'Development',
      },
      stdio: ['ignore', 'pipe', 'pipe'],
    }
  );

  proc.stderr.on('data', (chunk) => {
    const line = chunk.toString().trim();
    if (line) process.stderr.write(`[demo] ${line}\n`);
  });

  return proc;
}

async function waitForBlazorReady(page) {
  await page.waitForLoadState('networkidle');
  await page.waitForSelector('.demo-shell', { state: 'visible', timeout: 15000 });
  // Allow SignalR InteractiveServer circuit to attach.
  await page.waitForTimeout(700);
}

async function disableAnimations(page) {
  await page.addStyleTag({
    content: `
      *, *::before, *::after {
        animation-duration: 0.001ms !important;
        animation-delay: 0ms !important;
        transition-duration: 0.001ms !important;
        transition-delay: 0ms !important;
        caret-color: transparent !important;
      }
    `,
  });
}

async function waitForCopilotReply(page, minMessages) {
  await page.waitForFunction(
    (expected) => document.querySelectorAll('.copilot-message').length >= expected,
    minMessages,
    { timeout: 15000 }
  );
  // Wait for streaming indicator to clear so the full reply and visual blocks are rendered.
  await page.waitForFunction(
    () => !document.querySelector('.copilot-thinking'),
    undefined,
    { timeout: 20000 }
  );
  await page.waitForTimeout(450);
}

async function sendCopilotPrompt(page, prompt) {
  const textarea = page.locator('.copilot-textarea');
  await textarea.waitFor({ state: 'visible', timeout: 10000 });
  const beforeCount = await page.locator('.copilot-message').count();
  await textarea.fill(prompt);
  await page.locator('.copilot-send-btn').click();
  await waitForCopilotReply(page, beforeCount + 2);
}

async function ensureOpen(page) {
  const shell = page.locator('.copilot-shell');
  if (!(await shell.isVisible())) {
    await page.locator('[data-control="copilot-trigger"]').click();
    await shell.waitFor({ state: 'visible', timeout: 10000 });
    await page.waitForTimeout(250);
  }
}

async function ensureDocked(page) {
  await ensureOpen(page);
  const shell = page.locator('.copilot-shell');
  const layout = await shell.getAttribute('data-layout');
  if (layout !== 'docked') {
    await page.locator('.copilot-header-actions button[aria-pressed]').nth(1).click();
    await page.waitForFunction(
      () => document.querySelector('.copilot-shell')?.getAttribute('data-layout') === 'docked',
      undefined,
      { timeout: 10000 }
    );
    await page.waitForTimeout(250);
  }
}

async function ensureCompact(page) {
  await ensureOpen(page);
  const shell = page.locator('.copilot-shell');
  const layout = await shell.getAttribute('data-layout');
  if (layout === 'docked') {
    await page.locator('.copilot-header-actions button[aria-pressed]').nth(1).click();
    await page.waitForFunction(
      () => document.querySelector('.copilot-shell')?.getAttribute('data-layout') === 'compact',
      undefined,
      { timeout: 10000 }
    );
    await page.waitForTimeout(250);
  }
}

async function run() {
  fs.mkdirSync(outputDir, { recursive: true });

  let serverProc = null;
  if (!skipServer) {
    console.log(`Starting demo server at ${baseUrl}...`);
    serverProc = startDemoServer();
    await waitForServer(baseUrl);
  }

  const executablePath = findChromiumExecutable();
  if (executablePath) {
    console.log(`Using Chromium executable: ${executablePath}`);
  }

  let browser;
  try {
    browser = await chromium.launch({
      headless: true,
      ...(executablePath ? { executablePath } : {}),
    });

    const context = await browser.newContext({
      viewport: { width: 1440, height: 900 },
      deviceScaleFactor: 2,
      locale: 'en-US',
      timezoneId: 'UTC',
      colorScheme: 'light',
      reducedMotion: 'reduce',
    });

    const page = await context.newPage();

    // 1. Clean Store Dashboard
    await page.goto(`${baseUrl}/`, { waitUntil: 'networkidle' });
    await waitForBlazorReady(page);
    await disableAnimations(page);
    await page.evaluate(() => document.activeElement?.blur?.());
    await page.waitForTimeout(100);
    await page.screenshot({ path: path.join(outputDir, 'dashboard.png'), animations: 'disabled' });
    console.log('Saved dashboard.png');

    // 2. Hero: Dashboard with docked Copilot streaming summary + visual blocks
    await ensureDocked(page);
    await sendCopilotPrompt(page, 'Show me the store dashboard summary');
    await page.screenshot({ path: path.join(outputDir, 'dashboard-copilot.png'), animations: 'disabled' });
    console.log('Saved dashboard-copilot.png');

    // 3. Products Catalog with docked Copilot side panel + TableBlock
    await page.locator('.demo-nav-link', { hasText: 'Products' }).click();
    await page.waitForURL('**/products');
    await page.waitForTimeout(450);
    await ensureDocked(page);
    await page.locator('.copilot-header-actions button').nth(1).click();
    await page.waitForTimeout(250);
    await sendCopilotPrompt(page, 'Which products have low stock?');
    await page.screenshot({ path: path.join(outputDir, 'copilot-products-table.png'), animations: 'disabled' });
    console.log('Saved copilot-products-table.png');

    // 4. Orders page with docked Copilot showing order results
    await page.locator('.demo-nav-link', { hasText: 'Orders' }).click();
    await page.waitForURL('**/orders');
    await page.waitForTimeout(450);
    await ensureDocked(page);
    await page.locator('.copilot-header-actions button').nth(1).click();
    await page.waitForTimeout(250);
    await sendCopilotPrompt(page, 'List processing orders');
    await page.screenshot({ path: path.join(outputDir, 'orders-copilot.png'), animations: 'disabled' });
    console.log('Saved orders-copilot.png');

    // 5. Customers Directory + Copilot History view
    await page.locator('.demo-nav-link', { hasText: 'Customers' }).click();
    await page.waitForURL('**/customers');
    await page.waitForTimeout(450);
    await ensureDocked(page);
    await page.locator('.copilot-header-actions button').nth(0).click();
    await page.waitForSelector('.copilot-history', { state: 'visible', timeout: 10000 });
    await page.waitForTimeout(500);
    await page.screenshot({ path: path.join(outputDir, 'copilot-history.png'), animations: 'disabled' });
    console.log('Saved copilot-history.png');

    // 6. Persian (RTL) mode on Dashboard with Persian Copilot prompt + response
    await page.locator('.demo-nav-link', { hasText: 'Dashboard' }).click();
    await page.waitForURL(`${baseUrl}/`);
    await page.waitForTimeout(450);
    await page.locator('.copilot-header-actions button').nth(1).click();
    await page.waitForTimeout(200);
    // Close the panel so the top-right language toggle is unobstructed.
    await page.locator('.copilot-header-actions button').nth(3).click();
    await page.locator('.copilot-shell').waitFor({ state: 'hidden', timeout: 10000 });
    await page.waitForTimeout(200);
    // Switch demo language to Persian (RTL)
    await page.locator('.demo-topbar-actions button', { hasText: 'فارسی' }).click();
    await page.waitForFunction(
      () => document.querySelector('.demo-shell')?.getAttribute('dir') === 'rtl',
      undefined,
      { timeout: 10000 }
    );
    await page.waitForTimeout(350);
    await ensureDocked(page);
    await sendCopilotPrompt(page, 'خلاصه وضعیت فروشگاه و محصولات کمبود موجودی را بگو');
    await page.screenshot({ path: path.join(outputDir, 'copilot-persian-rtl.png'), animations: 'disabled' });
    console.log('Saved copilot-persian-rtl.png');
  } finally {
    if (browser) await browser.close();
    if (serverProc) {
      serverProc.kill('SIGTERM');
      await new Promise((resolve) => {
        serverProc.once('exit', resolve);
        setTimeout(() => {
          serverProc.kill('SIGKILL');
          resolve();
        }, 4000);
      });
    }
  }
}

run().catch((err) => {
  console.error(err);
  process.exit(1);
});
