#!/usr/bin/env node
// Baustein kopfbild: erzeugt das Kopfbild der Stamm-README project/assets/header.png aus
// project/assets/header.html oder header.svg (genau eine Quelle). Bei HTML wird das Element
// .header aufgenommen (sonst die Seite) bei 1600 Pixel Breite, bei SVG das Wurzelelement in
// seiner eigenen Größe. Playwright ist im package.json dieses Bausteins festgelegt; gerendert wird
// mit Microsoft Edge headless. Aufruf aus dem Repository-Stamm:
// npm ci --prefix project/tools/kopfbild && node project/tools/kopfbild/render-header.mjs
import { existsSync } from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const assets = path.join(ROOT, 'project', 'assets');
const sources = ['header.html', 'header.svg'].map(name => path.join(assets, name)).filter(existsSync);
if (sources.length !== 1) {
  throw new Error('project/assets/ braucht genau eine Quelle: header.html oder header.svg.');
}
const [source] = sources;
const target = path.join(assets, 'header.png');

function loadPlaywright() {
  try {
    return createRequire(import.meta.url)('playwright');
  } catch {
    throw new Error('Playwright fehlt: zuerst npm ci --prefix project/tools/kopfbild.');
  }
}

const { chromium } = loadPlaywright();
const browser = await chromium.launch({ channel: 'msedge', headless: true });
try {
  const page = await browser.newPage({ viewport: { width: 1600, height: 360 }, deviceScaleFactor: 1 });
  await page.goto(pathToFileURL(source).href, { waitUntil: 'load' });
  await page.evaluate(() => Promise.all([...document.images].map(image => image.decode())));
  let element;
  if (source.endsWith('.svg')) {
    element = page.locator('svg').first();
    const box = await element.boundingBox();
    await page.setViewportSize({ width: Math.ceil(box.width), height: Math.ceil(box.height) });
  } else {
    element = (await page.locator('.header').count()) ? page.locator('.header').first() : page.locator('body');
  }
  await element.screenshot({ path: target, type: 'png' });
  console.log(`Kopfbild geschrieben: ${path.relative(ROOT, target)}`);
} finally {
  await browser.close();
}
