import { HomeLoading } from "@/components/shell/HomeLoading";

/**
 * The command centre (E1). Plan 06-08 ships only its loading state, so the shell can be checked; plan 06-12 builds
 * the screen in its place.
 */
export default function SgHomePage() {
  return <HomeLoading />;
}
