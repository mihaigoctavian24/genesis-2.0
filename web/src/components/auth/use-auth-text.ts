"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { institutionQuery } from "@/lib/query/resources";
import type { Locale } from "@/i18n/locales";
import type { MappedAuthError } from "./auth-errors";
import { formatDomains, isAllowedAddress, placeholderAddress } from "./domains";

/** The institution's e-mail domains (empty until the public record loads) and the texts built from them. */
export function useAuthText() {
  const t = useTranslations("Auth");
  const locale = useLocale() as Locale;
  const { data } = useQuery(institutionQuery());
  const domains = data?.allowedEmailDomains ?? [];

  function domainMessage(): string {
    return domains.length > 0
      ? t("error.domain", { domains: formatDomains(domains, locale) })
      : t("error.domainGeneric");
  }

  function errorText(mapped: MappedAuthError): string {
    switch (mapped.key) {
      case "invalidCredentials":
        return t("error.invalidCredentials");
      case "domain":
        return domainMessage();
      case "weakPassword":
        return t("error.weakPassword");
      case "rateLimit":
        return t("error.rateLimit", { seconds: mapped.seconds ?? 60 });
      case "emailNotConfirmed":
        return t("error.emailNotConfirmed");
      case "invalidCode":
        return t("error.invalidCode");
      case "generic":
        return t("error.generic");
    }
  }

  /** The message for an address field, or undefined when the address is acceptable. */
  function addressError(email: string): string | undefined {
    if (email.trim() === "") {
      return t("error.emailRequired");
    }
    return isAllowedAddress(email.trim(), domains) ? undefined : domainMessage();
  }

  return {
    domains,
    placeholder: t("field.emailPlaceholder", { domain: placeholderAddress(domains) }),
    errorText,
    addressError,
  };
}
