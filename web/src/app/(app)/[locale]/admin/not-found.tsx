import { ShellNotFound } from "@/components/shell/ShellNotFound";

/** An address inside the administrator's area that leads nowhere, shown inside its shell (home: the users). */
export default function AdminNotFound() {
  return <ShellNotFound depth={1} suffix="/utilizatori" />;
}
