import Link from "next/link";

export type LinkTile = {
  key: string;
  href: string;
  label: string;
};

/** Category and cluster tiles. Each is a link with a 48 px target (NFR-11.1), named by its label. */
export function LinkGrid({ tiles }: { tiles: LinkTile[] }) {
  return (
    <ul className="grid">
      {tiles.map((tile) => (
        <li key={tile.key} className="card">
          <Link href={tile.href}>{tile.label}</Link>
        </li>
      ))}
    </ul>
  );
}
