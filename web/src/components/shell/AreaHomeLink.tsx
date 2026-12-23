"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import type { ReactNode } from "react";

/** The lime link back to the home of the area the address is in (`/ro/f/IM/x` → `/ro/f/IM`), after the locale. */
export function AreaHomeLink({
  depth,
  suffix,
  children,
}: {
  depth: number;
  suffix: string;
  children: ReactNode;
}) {
  const pathname = usePathname();
  const href = `${pathname
    .split("/")
    .slice(0, depth + 2)
    .join("/")}${suffix}`;
  return (
    <Link
      href={href}
      data-motion="lift press"
      className="lime-button rim shell-lift w-fit self-start max-md:mx-5"
    >
      {children}
    </Link>
  );
}
