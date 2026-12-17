// Renders the 16 OFMT preview PNGs from index.html/styles.css/app.js.
// Usage: npm install playwright && npx playwright install chromium && node tools/screenshot-renderer/render.mjs
// (In Freebuff, the preview_playwright tool can run the same steps without a local install.)

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..', '..');
const outDir = path.join(root, 'docs', 'screenshots');

const jobs = [
  { view: '00-asset-library', file: '00-asset-library.png', width: 1520, height: 980, scale: 2 },
  { view: '01-inventar', file: '01-inventar.png', width: 1520, height: 980, scale: 2 },
  { view: '02-viewport-item-karte', file: '02-viewport-item-karte.png', width: 654, height: 398, scale: 2 },
  { view: '03-eigenschaften', file: '03-eigenschaften.png', width: 1520, height: 980, scale: 2 },
  { view: '03b-eigenschaften-detail', file: '03b-eigenschaften-detail.png', width: 654, height: 455, scale: 2 },
  { view: '04-build-deploy', file: '04-build-deploy.png', width: 1520, height: 980, scale: 2 },
  { view: '04b-build-deploy-detail', file: '04b-build-deploy-detail.png', width: 452, height: 2664, scale: 2 },
  { view: '05-ersetzen', file: '05-ersetzen.png', width: 1520, height: 980, scale: 2 },
  { view: '06-uasset-workbench', file: '06-uasset-workbench.png', width: 1520, height: 980, scale: 2 },
  { view: '06b-uasset-workbench-json', file: '06b-uasset-workbench-json.png', width: 1520, height: 980, scale: 2 },
  { view: '06c-uasset-workbench-container', file: '06c-uasset-workbench-container.png', width: 1520, height: 980, scale: 2 },
  { view: '06d-uasset-workbench-diff', file: '06d-uasset-workbench-diff.png', width: 1520, height: 980, scale: 2 },
  { view: '07-ui-settings', file: '07-ui-settings.png', width: 1520, height: 980, scale: 2 },
  { view: '08-datatable-workflow', file: '08-datatable-workflow.png', width: 1520, height: 980, scale: 2 },
  { view: '09-paths-settings', file: '09-paths-settings.png', width: 1520, height: 980, scale: 2 },
  { view: '10-cook-datatable', file: '10-cook-datatable.png', width: 1520, height: 980, scale: 2 },
];

const css = fs.readFileSync(path.join(here, 'styles.css'), 'utf8');
const js = fs.readFileSync(path.join(here, 'app.js'), 'utf8');
const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><style>${css}</style></head><body><div id="app"></div><script>${js}</script></body></html>`;

export async function renderAll(browser, only = null) {
  const results = [];
  for (const job of jobs) {
    if (only && !only.includes(job.view)) continue;
    const context = await browser.newContext({
      viewport: { width: job.width, height: job.height },
      deviceScaleFactor: job.scale,
    });
    const page = await context.newPage();
    await page.setContent(html, { waitUntil: 'load' });
    await page.evaluate(view => window.renderView(view), job.view);
    await page.waitForFunction(() => window.__previewReady === true);
    const buffer = await page.screenshot({ type: 'png', fullPage: false });
    fs.writeFileSync(path.join(outDir, job.file), buffer);
    results.push({ file: job.file, bytes: buffer.length, width: job.width * job.scale, height: job.height * job.scale });
    await context.close();
  }
  return results;
}

if (import.meta.url === `file://${process.argv[1]}`) {
  const browser = await chromium.launch();
  try {
    const results = await renderAll(browser);
    for (const r of results) console.log(`${r.file}: ${r.width}x${r.height}, ${r.bytes} bytes`);
  } finally {
    await browser.close();
  }
}
