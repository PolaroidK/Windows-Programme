#!/usr/bin/env node
// Baustein kopfbild: erzeugt das Kopfbild der Stamm-README project/assets/header.png aus
// project/assets/header.html oder header.svg (genau eine Quelle). Bei HTML wird das Element
// .header aufgenommen (sonst die Seite) bei 1600 Pixel Breite, bei SVG das Wurzelelement in
// seiner eigenen Größe. Playwright stammt aus dem ersten versionierten package.json mit
// Playwright-Abhängigkeit, dessen Pakete installiert sind; gerendert wird mit Microsoft Edge
// headless. Aufruf aus dem Repository-Stamm: node project/tools/render-header.mjs
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath, pathToFileURL } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const assets = path.join(ROOT, 'project', 'assets');
const sources = ['header.html', 'header.svg'].map(name => path.join(assets, name)).filter(existsSync);
if (sources.length !== 1) {
  throw new Error('project/assets/ braucht genau eine Quelle: header.html oder header.svg.');
}
const [source] = sources;
const target = path.join(assets, 'header.png');

function loadPlaywright() {
  const manifests = execFileSync('git', ['ls-files', '-z', '--', '*package.json'], { cwd: ROOT })
    .toString('utf8').split('\0').filter(Boolean);
  for (const manifest of manifests) {
    const file = path.join(ROOT, manifest);
    const data = JSON.parse(readFileSync(file, 'utf8'));
    // @playwright/test liefert dasselbe chromium; ein Repository braucht dafür keine zweite Abhängigkeit.
    for (const name of ['playwright', '@playwright/test']) {
      if (!data.dependencies?.[name] && !data.devDependencies?.[name]) continue;
      try {
        return createRequire(file)(name);
      } catch {
        // In diesem Bereich nicht installiert; nächsten versuchen.
      }
    }
  }
  throw new Error('Kein installiertes Playwright gefunden: zuerst npm ci in einem Bereich mit Playwright-Abhängigkeit.');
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
