import { UsersLoading } from "@/components/shell/UsersLoading";

/**
 * The users and roles screen (B2). Plan 06-09 ships only its loading state, so the shell can be checked; plan 06-17
 * builds the screen in its place.
 */
export default function AdminUsersPage() {
  return <UsersLoading />;
}
