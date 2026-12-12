// Renders the brand's icon masters (this folder) to the app's launcher icons, Android and iOS (DEC-029).
// From the repository root, with the web's Playwright and its Chromium:
//   NODE_PATH=web/node_modules node Docs/marketing/brand/render-icons.cjs
// Android: the legacy rounded icon (48 dp) and the adaptive icon's foreground (108 dp) at each density.
// iOS: every size in AppIcon's Contents.json from the square icon, opaque (the App Store refuses alpha).
const fs = require('fs');
const path = require('path');
const { chromium } = require('@playwright/test');

const root = path.resolve(__dirname, '../../..');
const brand = path.join(root, 'Docs/marketing/brand');
const res = path.join(root, 'mobile/android/app/src/main/res');
const ios = path.join(root, 'mobile/ios/Runner/Assets.xcassets/AppIcon.appiconset');

const logo = fs.readFileSync(path.join(brand, 'logo-steps.svg'), 'utf8');
// The rounded icon as the owner drew it (group a2), for Android's legacy launcher icon.
const rounded = logo.replace(/^<svg[^>]*>/, '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512">')
  .replace(/<\/defs>[\s\S]*<\/svg>\s*$/, '</defs><use href="#a2"/></svg>');
const square = fs.readFileSync(path.join(brand, 'icon-square.svg'), 'utf8');
const foreground = fs.readFileSync(path.join(brand, 'icon-android-foreground.svg'), 'utf8');

const densities = { mdpi: 1, hdpi: 1.5, xhdpi: 2, xxhdpi: 3, xxxhdpi: 4 };

async function render(page, svg, size, file, { transparent }) {
  const sized = svg.replace(/^<svg /, `<svg width="${size}" height="${size}" `);
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(`<html><body style="margin:0;background:transparent">${sized}</body></html>`);
  await page.locator('svg').first().screenshot({ path: file, omitBackground: transparent });
  console.log(path.relative(root, file), size);
}

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ deviceScaleFactor: 1 });
  for (const [density, scale] of Object.entries(densities)) {
    await render(page, rounded, 48 * scale, path.join(res, `mipmap-${density}`, 'ic_launcher.png'), { transparent: true });
    await render(page, foreground, 108 * scale, path.join(res, `mipmap-${density}`, 'ic_launcher_foreground.png'), { transparent: true });
  }
  const contents = JSON.parse(fs.readFileSync(path.join(ios, 'Contents.json'), 'utf8'));
  const done = new Set();
  for (const image of contents.images) {
    if (!image.filename || done.has(image.filename)) continue;
    done.add(image.filename);
    const size = Math.round(parseFloat(image.size) * parseFloat(image.scale));
    await render(page, square, size, path.join(ios, image.filename), { transparent: false });
  }
  await browser.close();
})();
