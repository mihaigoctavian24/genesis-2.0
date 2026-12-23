import { notFound } from "next/navigation";

/**
 * Any address in this area that no screen owns: the not-found screen of the segment renders in the main frame, so
 * the shell around it stays and the person can still use the rail. Screens that exist take precedence.
 */
export default function UnknownAreaScreen() {
  notFound();
}
