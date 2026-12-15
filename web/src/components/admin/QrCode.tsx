import qrcode from "qrcode-generator";

// ST-091: the authenticator key as a QR code, drawn here as SVG so the key never leaves the page
// (security review S-3: no image service, no file). Each dark module is one square.

const QUIET_ZONE_MODULES = 4;

type QrCodeProps = { value: string; label: string };

export function QrCode({ value, label }: QrCodeProps) {
  const code = qrcode(0, "M");
  code.addData(value);
  code.make();
  const count = code.getModuleCount();
  const size = count + QUIET_ZONE_MODULES * 2;
  const squares: string[] = [];
  for (let row = 0; row < count; row++)
    for (let column = 0; column < count; column++)
      if (code.isDark(row, column))
        squares.push(`M${column + QUIET_ZONE_MODULES} ${row + QUIET_ZONE_MODULES}h1v1h-1z`);
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox={`0 0 ${size} ${size}`}
      width={size * 5}
      height={size * 5}
      shapeRendering="crispEdges"
    >
      <rect width={size} height={size} fill="#fff" />
      <path d={squares.join("")} fill="#000" />
    </svg>
  );
}
