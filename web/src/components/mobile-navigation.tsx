"use client";

import { useState } from "react";
import Link from "next/link";
import { ArrowRight, Menu, X } from "lucide-react";
import { LogoutButton } from "@/components/logout-button";

type MobileNavigationProps = {
  isSignedIn: boolean;
};

export function MobileNavigation({ isSignedIn }: MobileNavigationProps) {
  const [open, setOpen] = useState(false);

  function closeMenu() {
    setOpen(false);
  }

  return (
    <div className="mobile-navigation">
      <button
        className="mobile-menu-toggle"
        type="button"
        aria-label={open ? "Close navigation menu" : "Open navigation menu"}
        aria-expanded={open}
        aria-controls="mobile-navigation-panel"
        onClick={() => setOpen((current) => !current)}
      >
        {open ? <X size={22} /> : <Menu size={22} />}
        <span>{open ? "Close" : "Menu"}</span>
      </button>

      {open && (
        <nav
          id="mobile-navigation-panel"
          className="mobile-navigation-panel"
          aria-label="Mobile navigation"
          onClick={closeMenu}
        >
          <Link href="/#events">Explore events</Link>
          <Link href="/organiser">Organise</Link>
          <Link href="/door">Door staff</Link>

          {isSignedIn ? (
            <>
              <Link href="/tickets">My Tickets</Link>
              <div className="mobile-navigation-logout">
                <LogoutButton />
              </div>
            </>
          ) : (
            <>
              <Link href="/login">Sign in</Link>
              <Link href="/register" className="mobile-navigation-cta">
                Get started <ArrowRight size={15} />
              </Link>
            </>
          )}
        </nav>
      )}
    </div>
  );
}
