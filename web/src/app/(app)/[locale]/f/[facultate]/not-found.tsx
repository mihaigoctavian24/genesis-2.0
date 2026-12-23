import { ShellNotFound } from "@/components/shell/ShellNotFound";

/** An address inside a faculty's area that leads nowhere, shown inside its shell (home: `/f/IM`). */
export default function FacultyNotFound() {
  return <ShellNotFound depth={2} />;
}
