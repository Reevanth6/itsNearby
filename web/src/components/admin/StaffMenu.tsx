"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { BrandLogo } from "@/components/BrandLogo";
import { ConsoleAccount } from "@/components/ConsoleAccount";
import { SignOutNotice } from "@/components/SignOutNotice";
import { STAFF_PAGES } from "./staff-pages";

/**
 * The console's menu (ST-097 slice 6): at the side of a wide window, above the page on a phone.
 * Over it the account (BUG-063), and a sign-out our server hasn't confirmed yet (DEC-097).
 */
export function StaffMenu() {
  const path = usePathname();
  return (
    <header className="staff-menu">
      <div className="staff-top">
        <Link href="/admin" className="brand">
          <BrandLogo />
          <span className="muted">Staff console</span>
        </Link>
        {/* Another page finds it closed. */}
        <ConsoleAccount key={path} locale="en" staysOpen />
      </div>
      <SignOutNotice locale="en" />
      <nav aria-label="Staff pages">
        <ul>
          {STAFF_PAGES.map(({ href, menu }) => (
            <li key={href}>
              <Link href={href} aria-current={currentOf(path, href)}>
                {menu}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
    </header>
  );
}

/** The page itself, or the queue that the case, ticket or person open now belongs to. */
function currentOf(path: string, href: string): "page" | "true" | undefined {
  if (path === href) return "page";
  return path.startsWith(`${href}/`) ? "true" : undefined;
}
