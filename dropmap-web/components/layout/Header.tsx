"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";

type NavItem = { href: string; label: string; exact?: boolean };

const NAV_ITEMS: NavItem[] = [
  { href: "/", label: "Etusivu", exact: true },
  { href: "/map", label: "Map" },
];

function IconUser(props: React.SVGProps<SVGSVGElement>) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" {...props}>
      <path
        d="M12 12a4 4 0 1 0-4-4 4 4 0 0 0 4 4Zm0 2c-4.418 0-8 2.239-8 5v1h16v-1c0-2.761-3.582-5-8-5Z"
        fill="currentColor"
      />
    </svg>
  );
}

function IconSearch(props: React.SVGProps<SVGSVGElement>) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" {...props}>
      <path
        d="M10.5 3a7.5 7.5 0 1 0 4.62 13.41l3.73 3.73 1.41-1.41-3.73-3.73A7.5 7.5 0 0 0 10.5 3Zm0 2a5.5 5.5 0 1 1-5.5 5.5A5.506 5.506 0 0 1 10.5 5Z"
        fill="currentColor"
      />
    </svg>
  );
}

function IconMenu(props: React.SVGProps<SVGSVGElement>) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" {...props}>
      <path d="M4 7h16v2H4V7Zm0 8h16v2H4v-2Zm0-4h16v2H4v-2Z" fill="currentColor" />
    </svg>
  );
}

export default function Header() {
  const pathname = usePathname();

  const isActive = (item: NavItem) => {
    if (item.exact) return pathname === item.href;
    return pathname.startsWith(item.href);
  };

  return (
    <header className="site-header" role="banner">
      <div className="site-header__inner container-lg">
        {/* LEFT: Brand */}
        <div className="site-header__left">
          <Link href="/" className="brand" aria-label="Dropmap — etusivu">
            <span className="brand__mark" aria-hidden="true">
              {/* Logo-mark (inline SVG) */}
              <svg className="brand__logo" viewBox="0 0 32 32" aria-hidden="true" focusable="false">
                <path
                  d="M16 2.5c6.9 0 12.5 5.6 12.5 12.5S22.9 27.5 16 27.5 3.5 21.9 3.5 15 9.1 2.5 16 2.5Z"
                  fill="currentColor"
                  opacity="0.12"
                />
                <path
                  d="M16 6.5c4.7 0 8.5 3.8 8.5 8.5s-3.8 8.5-8.5 8.5S7.5 19.7 7.5 15 11.3 6.5 16 6.5Z"
                  fill="currentColor"
                  opacity="0.22"
                />
                <path
                  d="M16 9.5a5.5 5.5 0 1 1 0 11 5.5 5.5 0 0 1 0-11Zm0 2a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7Z"
                  fill="currentColor"
                />
              </svg>
            </span>

            <span className="brand__text">
              <span className="brand__name">Dropmap</span>
              <span className="brand__tagline">Replay analytics</span>
            </span>
          </Link>
        </div>

        {/* CENTER: Primary navigation (no new links added) */}
        <nav className="site-header__center site-nav" aria-label="Päävalikko">
          <ul className="site-nav__list">
            {NAV_ITEMS.map((item) => {
              const active = isActive(item);
              return (
                <li key={item.href} className="site-nav__item">
                  <Link
                    href={item.href}
                    className={`site-nav__link${active ? " is-active" : ""}`}
                    aria-current={active ? "page" : undefined}
                  >
                    {item.label}
                  </Link>
                </li>
              );
            })}
          </ul>
        </nav>

        {/* RIGHT: Search + Auth + User */}
        <div className="site-header__right">
          {/* Search (non-link) */}
          <div className="header-search" role="search" aria-label="Haku">
            <IconSearch className="header-search__icon" />
            <input
              className="header-search__input"
              type="search"
              name="q"
              placeholder="Hae…"
              autoComplete="off"
              aria-label="Hae sivustolta"
            />
            <kbd className="header-search__kbd" aria-hidden="true">
              Ctrl K
            </kbd>
          </div>

          {/* Auth actions (buttons now; you can wire later) */}
          <div className="header-auth" aria-label="Käyttäjätoiminnot">
            <button type="button" className="btn btn--ghost">
              Log in
            </button>
            <button type="button" className="btn btn--primary">
              Sign up
            </button>

            {/* User avatar bubble (button, no link) */}
            <button
              type="button"
              className="user-bubble"
              aria-label="Avaa käyttäjävalikko"
              aria-haspopup="menu"
              aria-expanded="false"
            >
              <span className="user-bubble__ring" aria-hidden="true" />
              <span className="user-bubble__avatar" aria-hidden="true">
                <IconUser className="user-bubble__icon" />
              </span>
            </button>

            {/* Mobile menu toggle (button, no links) */}
            <button type="button" className="icon-btn" aria-label="Avaa valikko">
              <IconMenu className="icon-btn__icon" />
            </button>
          </div>
        </div>
      </div>

      {/* Optional bottom divider/glow */}
      <div className="site-header__divider" aria-hidden="true" />
    </header>
  );
}
