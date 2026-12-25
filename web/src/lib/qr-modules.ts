import qrcode from "qrcode-generator";

// A QR code as squares to draw in the page (ST-091, ST-098): no image service and no file, so what
// it holds never leaves the page.

/** M survives a little dirt; H still reads with a logo over its middle. */
export type QrLevel = "M" | "H";

/** The code's side and its dark squares as an SVG path, in modules, `margin` light ones around. */
export function qrModules(value: string, level: QrLevel, margin = 0) {
  const code = qrcode(0, level);
  code.addData(value);
  code.make();
  const count = code.getModuleCount();
  const squares: string[] = [];
  for (let row = 0; row < count; row++)
    for (let column = 0; column < count; column++)
      if (code.isDark(row, column)) squares.push(`M${column + margin} ${row + margin}h1v1h-1z`);
  return { size: count + margin * 2, path: squares.join("") };
}
