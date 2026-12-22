import type { QueryClient } from "@tanstack/react-query";
import { cookies } from "next/headers";
import type { MeDto } from "@/lib/api/client";
import { createServerApi } from "@/lib/api/server";
import { facultiesQuery } from "@/lib/query/reference";
import { meQuery } from "@/lib/query/resources";
import { ACTIVE_ROLE_COOKIE, resolveActiveRole, type ActiveRole } from "./active-role";

/**
 * Server components only: the role to show for this request, from the `active_role` cookie checked against `/me`.
 * It prefetches `/me` and `/faculties` into the request's query client, so the shell hydrates with them. A failed
 * call leaves the entry out and the answer `null`: the layout decides what to show (plan 09 adds the guard).
 */
export async function loadActiveRole(
  queryClient: QueryClient,
  api = createServerApi(),
): Promise<{ active: ActiveRole | null; me: MeDto | null }> {
  const [me, faculties] = await Promise.all([
    queryClient.fetchQuery(meQuery(api)).catch(() => null),
    queryClient.fetchQuery({ ...facultiesQuery(api) }).catch(() => null),
  ]);
  if (me === null) {
    return { active: null, me: null };
  }
  const cookie = (await cookies()).get(ACTIVE_ROLE_COOKIE)?.value;
  return { active: resolveActiveRole(me, cookie, faculties ?? []), me };
}
