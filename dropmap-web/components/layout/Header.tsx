"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";

export default function Header() {
  const pathname = usePathname();
  const isHome = pathname === "/";
  const isMap = pathname === "/map";

  return (
    <header>
      <nav aria-label="Päävalikko">
        <Link
          href="/"
          aria-current={isHome ? "page" : undefined}
        >
          Etusivu
        </Link>


        <Link
        href="/map"
        aria-current={isMap ? "page" : undefined}
        >
        Map
        </Link>

      </nav>
    </header>
  );
}
