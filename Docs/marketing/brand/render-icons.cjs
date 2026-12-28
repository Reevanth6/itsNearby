// Renders the PeekNear logo (DEC-103), whose masters are the web's own files, to what the apps hold (DEC-095)
// and to the picture of a shared link (`web/public/brand/share-card.png`, 02 §4.2).
// From the repository root, with the web's Playwright and its Chromium:
//   NODE_PATH=web/node_modules node Docs/marketing/brand/render-icons.cjs
// In the app: the pin and the wordmark in a line, 28 dp high, on light and on dark, at each density.
// Android: the legacy rounded icon (48 dp) and the adaptive icon's foreground (108 dp) at each density.
// iOS: every size in AppIcon's Contents.json from the square icon, opaque (the App Store refuses alpha).
const fs = require('fs');
const path = require('path');
const { chromium } = require('@playwright/test');

const root = path.resolve(__dirname, '../../..');
const res = path.join(root, 'mobile/android/app/src/main/res');
const ios = path.join(root, 'mobile/ios/Runner/Assets.xcassets/AppIcon.appiconset');
const assets = path.join(root, 'mobile/assets/brand');
const read = (file) => fs.readFileSync(path.join(root, file), 'utf8');

const pin = read('web/public/brand/pin.svg');
const rounded = read('web/src/app/icon.svg');
const square = rounded.replace(' rx="113"', '');
if (square === rounded) throw new Error('icon.svg has no rounded corners to take off');
// 57 units high in the middle of 108: inside the circle of 66 that every launcher's shape keeps.
const placed = (width, height, x, y) =>
  pin.replace(/^<svg /, `<svg x="${x}" y="${y}" width="${width}" height="${height}" `);
const foreground = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 108 108">${placed(44, 57, 32, 25.5)}</svg>`;

const wordmark = read('web/src/components/BrandLogo.tsx');
const pathOf = (name) => {
  // The path is written as pieces in a list, joined: `NAME_PATH = ["...", "..."].join("")`.
  const start = wordmark.indexOf(`${name}_PATH = [`);
  if (start < 0) throw new Error(`BrandLogo.tsx has no ${name}_PATH`);
  const list = wordmark.slice(start, wordmark.indexOf(']', start));
  return list.match(/"[^"]+"/g).map((piece) => piece.slice(1, -1)).join('');
};
const box = /WORDMARK_BOX = "([^"]+)"/.exec(wordmark);
if (!box) throw new Error('BrandLogo.tsx has no WORDMARK_BOX');
const [, , boxWidth, boxHeight] = box[1].split(' ').map(Number);
// The wordmark `width` wide, its middle on `middle`: a longer name gets lower letters, not a wider logo.
const letters = (ink, x, middle, width) => {
  const height = (width * boxHeight) / boxWidth;
  return (
    `<svg x="${x}" y="${middle - height / 2}" width="${width}" height="${height}" viewBox="${box[1]}">` +
    `<path d="${pathOf('PEEK')}" fill="${ink}"/><path d="${pathOf('NEAR')}" fill="#FFB300"/></svg>`
  );
};
const logo = (ink) =>
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 114 28">${placed(22, 28, 0, 0)}` +
  `${letters(ink, 28, 14.4, 86)}</svg>`;

// A shared link's picture, 1200 x 630: the logo, then what the product is, in the app's own Inter.
const inter = fs.readFileSync(path.join(root, 'mobile/assets/fonts/Inter-SemiBold.ttf')).toString('base64');
const shareLines = ['Find products, shops and services near you', 'in Bengaluru'];
const shareCard =
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 630"><style>@font-face{font-family:Card;` +
  `src:url(data:font/ttf;base64,${inter})}text{font:600 41px Card;fill:#0F141E;text-anchor:middle}</style>` +
  `<rect width="1200" height="630" fill="#fff"/>${placed(141, 183, 222, 133)}${letters('#151B2E', 397, 215, 583)}` +
  shareLines.map((line, at) => `<text x="600" y="${407 + 57 * at}">${line}</text>`).join('') +
  `<rect y="606" width="1200" height="24" fill="#FFB300"/></svg>`;

const densities = { mdpi: 1, hdpi: 1.5, xhdpi: 2, xxhdpi: 3, xxxhdpi: 4 };

async function render(page, svg, width, height, file, { transparent }) {
  const sized = svg.replace(/^<svg /, `<svg width="${width}" height="${height}" `);
  await page.setViewportSize({ width, height });
  await page.setContent(`<html><body style="margin:0;background:transparent">${sized}</body></html>`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  await page.screenshot({ path: file, omitBackground: transparent });
  console.log(path.relative(root, file), width, height);
}

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ deviceScaleFactor: 1 });
  for (const [density, scale] of Object.entries(densities)) {
    const at = (name) => path.join(res, `mipmap-${density}`, name);
    await render(page, rounded, 48 * scale, 48 * scale, at('ic_launcher.png'), { transparent: true });
    await render(page, foreground, 108 * scale, 108 * scale, at('ic_launcher_foreground.png'), { transparent: true });
  }
  // The pin gets a light edge on dark by its own media query.
  for (const [name, ink, colorScheme] of [['logo', '#0F141E', 'light'], ['logo_dark', '#F3F5F8', 'dark']]) {
    await page.emulateMedia({ colorScheme });
    for (const scale of Object.values(densities)) {
      const folder = scale === 1 ? '' : `${scale.toFixed(1)}x`;
      await render(page, logo(ink), 114 * scale, 28 * scale, path.join(assets, folder, `${name}.png`), {
        transparent: true,
      });
    }
  }
  await page.emulateMedia({ colorScheme: 'light' });
  await page.setContent(`<html><body style="margin:0">${shareCard}</body></html>`);
  await page.evaluate(() => document.fonts.ready);
  await render(page, shareCard, 1200, 630, path.join(root, 'web/public/brand/share-card.png'), {
    transparent: false,
  });
  const contents = JSON.parse(fs.readFileSync(path.join(ios, 'Contents.json'), 'utf8'));
  const done = new Set();
  for (const image of contents.images) {
    if (!image.filename || done.has(image.filename)) continue;
    done.add(image.filename);
    const size = Math.round(parseFloat(image.size) * parseFloat(image.scale));
    await render(page, square, size, size, path.join(ios, image.filename), { transparent: false });
  }
  await browser.close();
})();
