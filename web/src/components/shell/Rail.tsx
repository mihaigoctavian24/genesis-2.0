import { getTranslations } from "next-intl/server";
import Link from "next/link";
import type { ActiveRoleName } from "@/lib/roles/active-role";
import { Icon } from "./icons";
import { RailPill } from "./RailPill";
import { RailLink, SettingsLink } from "./RailLink";
import { railZones } from "./zones";

/**
 * The rail of the shell (64 px): the logo, the zones of the role, the label of the app and the cog. It is a Server
 * Component; only the links are client islands. It lives in the layout of the route group, so it is the same DOM
 * node on every navigation and never animates (the persistent shell).
 */
export async function Rail({
  role,
  homeHref,
  faculty,
}: {
  role: ActiveRoleName;
  homeHref: string;
  faculty: string | null;
}) {
  const t = await getTranslations("Shell");
  return (
    <div data-shell-region="rail" className="hidden w-16 shrink-0 flex-col gap-2.5 md:flex">
      <nav
        aria-label={t("nav.rail")}
        className="rail-surface flex min-h-0 flex-1 flex-col items-center gap-2 py-3.5"
      >
        <Link
          href={homeHref}
          aria-label={t("nav.home")}
          data-motion="lift press"
          className="rail-lift flex h-10 w-10 items-center justify-center text-white outline-offset-2 focus-visible:outline-2 focus-visible:outline-c-lime"
        >
          <Icon name="asterisk" size={22} />
        </Link>
        <span aria-hidden="true" className="h-px w-7 bg-[#FFFFFF1F]" />
        {railZones(role).map((zone) => (
          <RailLink key={zone.id} role={role} zoneId={zone.id} faculty={faculty} />
        ))}
      </nav>
      <div className="rail-pill flex h-[170px] shrink-0 items-center justify-center">
        <RailPill withSemester={role === "general_secretariat"} />
      </div>
      <div className="rail-pill flex h-16 shrink-0 items-center justify-center">
        <SettingsLink />
      </div>
    </div>
  );
}
