import { hasLocale } from "next-intl";
import { getRequestConfig } from "next-intl/server";
import { FORMATS, INSTITUTION_TIME_ZONE } from "@/lib/format";
import { loadMessages } from "./load-messages";
import { routing } from "./routing";

export default getRequestConfig(async ({ requestLocale }) => {
  const requested = await requestLocale;
  const locale = hasLocale(routing.locales, requested) ? requested : routing.defaultLocale;

  return {
    locale,
    messages: await loadMessages(locale),
    timeZone: INSTITUTION_TIME_ZONE,
    formats: FORMATS,
  };
});
