import { notFound } from "next/navigation";

/**
 * Any address under `sg` that no screen owns: the not-found screen of the segment (`../not-found.tsx`) renders in
 * the main frame, so the shell around it stays and the person can still use the rail. Screens that exist take
 * precedence over this catch-all.
 */
export default function UnknownSgScreen() {
  notFound();
}
