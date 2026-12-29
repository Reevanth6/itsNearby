import { useMemo } from "react";
import { NEAR_PATH, PEEK_PATH, WORDMARK_BOX } from "@/components/BrandLogo";
import { BRAND_NAME } from "@/lib/brand";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { qrModules } from "@/lib/qr-modules";
import { fitName, type StandeeLine } from "@/lib/standee";

// The standee as the owner approved it (ST-098, DEC-083), drawn after their template. The box is A5
// in millimetres; A4 is the same drawing, larger. Its colours are the paper's, so they don't follow
// the dark theme.

const INK = "#0f141e";
const AMBER = "#ffb300";
const CREAM = "#fff7e0";
const PALE_AMBER = "#ffdf97";
const PIN = "/brand/pin.svg";
const CODE = { x: 42, y: 110, side: 64 };
/** The pin's white square: about 4 % of the code, of the 30 % that level H can lose. */
const PIN_SHARE = 0.2;
const NAME_BASELINE_MM = 81;
const FIRST_OF_TWO_BASELINE_MM = 76.5;

/** The paper is printed in English while Kannada isn't offered (DEC-071). */
const PAPER = "en";

type StandeeDrawingProps = {
  name: string;
  line: StandeeLine;
  address: string;
  /** What a screen reader hears instead of the drawing. */
  label: string;
};

export function StandeeDrawing({ name, line, address, label }: StandeeDrawingProps) {
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox="0 0 148 210"
      preserveAspectRatio="none"
      fill={INK}
      textAnchor="middle"
    >
      <Background />
      <image href={PIN} x="58.5" y="9" width="31" height="38" />
      {/* 54 wide, so 54 x 116 / 549 = 11.41 high by `WORDMARK_BOX`, its middle at 54.9: a new
          name's box changes the height and `y`. */}
      <svg x="47" y="49.2" width="54" height="11.41" viewBox={WORDMARK_BOX}>
        <path d={PEEK_PATH} />
        <path d={NEAR_PATH} fill={AMBER} />
      </svg>
      <text x="74" y="65" fontSize="2.9" fontWeight="600" letterSpacing=".45">
        {tp(PAPER, "wp.standee.print.tagline").toUpperCase()}
      </text>
      <Name name={name} />
      <VerifiedLabel />
      <rect x="35" y="103" width="78" height="89" rx="6" fill="#fff" stroke={AMBER} />
      <Code address={address} />
      <text x="74" y="184.5" fontSize="5.2" fontWeight="800">
        {tp(PAPER, `wp.standee.print.${line}`)}
      </text>
      <rect y="198" width="148" height="12" />
      <text x="74" y="205.5" fontSize="4" fill="#fff">
        {tp(PAPER, "wp.standee.print.poweredBy")} <tspan fontWeight="700">{BRAND_NAME}</tspan>
      </text>
    </svg>
  );
}

function Background() {
  return (
    <>
      <rect width="148" height="210" fill="#fff" />
      <g fill={CREAM}>
        <path d="M72 0C97 4 103 18 111 32S130 55 148 56V0z" />
        <path d="M148 106C137 120 122 125 104 127S70 160 60 198H148z" />
        <path d="M0 124C18 122 34 130 47 143S68 175 84 198H0z" />
      </g>
      <g fill="none" stroke="#fbe3a9" strokeWidth=".7">
        <path d="M106 0 148 27M100 4 139 34 148 36M139 34V55M118 34 135 14" />
        <path d="M0 142 34 172 50 198M14 124 42 152M0 160 24 137M20 184 46 154M34 172 60 192" />
      </g>
      <circle cx="148" cy="1" r="28" fill={PALE_AMBER} />
      <circle cx="148" cy="1" r="34" fill="none" stroke={AMBER} strokeWidth=".7" />
      <circle cx="125" cy="47" r="5" fill="#ffc95a" />
      <circle cx="0" cy="193" r="28" fill={PALE_AMBER} />
      <circle cx="0" cy="193" r="35" fill="none" stroke={AMBER} strokeWidth=".7" />
    </>
  );
}

function Name({ name }: { name: string }) {
  const { lines, sizeMm } = fitName(name);
  const top = lines.length === 1 ? NAME_BASELINE_MM : FIRST_OF_TWO_BASELINE_MM;
  return lines.map((text, at) => (
    <text
      key={at}
      className="standee-name"
      x="74"
      y={top + at * sizeMm * 1.1}
      fontSize={sizeMm}
      fontWeight="800"
    >
      {text}
    </text>
  ));
}

function VerifiedLabel() {
  return (
    <>
      <rect x="49.5" y="90" width="49" height="8" rx="2" fill={AMBER} />
      <path
        d="m52.3 94.2 1.5 1.5 3-3.4"
        fill="none"
        stroke={INK}
        strokeWidth=".9"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <text x="77.5" y="95.5" fontSize="4.3" fontWeight="700">
        {tp(PAPER, "wp.standee.print.verified")}
      </text>
    </>
  );
}

function Code({ address }: { address: string }) {
  const { size, path } = useMemo(() => qrModules(address, "H"), [address]);
  const pinSide = CODE.side * PIN_SHARE;
  const inset = (CODE.side - pinSide) / 2;
  const [x, y] = [CODE.x + inset, CODE.y + inset];
  return (
    <>
      <svg
        x={CODE.x}
        y={CODE.y}
        width={CODE.side}
        height={CODE.side}
        viewBox={`0 0 ${size} ${size}`}
        shapeRendering="crispEdges"
      >
        <path d={path} fill="#000" />
      </svg>
      <rect x={x} y={y} width={pinSide} height={pinSide} rx="1.5" fill="#fff" />
      <image href={PIN} x={x + 1} y={y + 1} width={pinSide - 2} height={pinSide - 2} />
    </>
  );
}

/** The drawing in words, in the page's language. */
export function standeeLabel(locale: Locale, name: string, line: StandeeLine): string {
  return tp(locale, "wp.standee.preview", { name, line: tp(PAPER, `wp.standee.print.${line}`) });
}
