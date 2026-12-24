import { useMemo } from "react";
import { qrModules } from "@/lib/qr-modules";

// ST-091: the authenticator key as a QR code, drawn here as SVG so the key never leaves the page
// (security review S-3: no image service, no file). Each dark module is one square.

const QUIET_ZONE_MODULES = 4;

type QrCodeProps = { value: string; label: string };

export function QrCode({ value, label }: QrCodeProps) {
  // Drawn once per key, not on each keystroke in the code field below it.
  const { size, path } = useMemo(() => qrModules(value, "M", QUIET_ZONE_MODULES), [value]);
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
      <path d={path} fill="#000" />
    </svg>
  );
}
