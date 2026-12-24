import Link from "next/link";
import { Icon, type IconName } from "./Icon";

export type LinkTile = {
  key: string;
  href: string;
  label: string;
  icon?: IconName;
};

/** Category and cluster tiles: each a link named by its label, with a 48 px target (NFR-11.1). */
export function LinkGrid({ tiles }: { tiles: LinkTile[] }) {
  return (
    <ul className="grid">
      {tiles.map((tile) => (
        <li key={tile.key} className="card">
          <Link href={tile.href}>
            {tile.icon !== undefined && (
              <span className="tile-icon">
                <Icon name={tile.icon} />
              </span>
            )}
            {tile.label}
          </Link>
        </li>
      ))}
    </ul>
  );
}
