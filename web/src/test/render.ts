import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { act, createElement, type ComponentType, type ReactElement, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import en from "../../messages/en.json";
import ro from "../../messages/ro.json";

/*
 * A tiny render helper for component tests (react-dom/client + act), used instead of Testing Library. Tests that
 * use it run under `// @vitest-environment jsdom`.
 */

// Both providers declare `children` as required, which `createElement` cannot see in its third argument.
const QueryProvider = QueryClientProvider as ComponentType<{
  client: QueryClient;
  children?: ReactNode;
}>;
const IntlProvider = NextIntlClientProvider as ComponentType<{
  locale: string;
  messages: Record<string, unknown>;
  children?: ReactNode;
}>;

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

export const institution = {
  name: "Universitatea Demo",
  shortName: "UDEMO",
  logoUrl: null,
  allowedEmailDomains: ["ura.example", "stud.ura.example"],
  studentEmailDomains: ["stud.ura.example"],
};

export interface RenderOptions {
  locale?: "ro" | "en";
  /** Seeds the public institution record, so nothing is fetched. Pass `null` to leave the cache empty. */
  institution?: typeof institution | null;
  /** Other cache entries to seed, as `[queryKey, data]`. */
  seed?: [readonly unknown[], unknown][];
  /** The query client to use (to inspect the cache from the test). */
  client?: QueryClient;
}

export interface Rendered {
  container: HTMLElement;
  unmount: () => void;
}

export async function render(ui: ReactElement, options: RenderOptions = {}): Promise<Rendered> {
  const locale = options.locale ?? "ro";
  const client =
    options.client ?? new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const data = options.institution === undefined ? institution : options.institution;
  if (data !== null) {
    client.setQueryData(["institution"], data);
  }
  for (const [key, value] of options.seed ?? []) {
    client.setQueryData(key, value);
  }
  const container = document.createElement("div");
  document.body.append(container);
  const root = createRoot(container);
  act(() => {
    root.render(
      createElement(
        QueryProvider,
        { client },
        createElement(IntlProvider, { locale, messages: locale === "ro" ? ro : en }, ui),
      ),
    );
  });
  await settle();
  return {
    container,
    unmount: () => {
      act(() => root.unmount());
      container.remove();
    },
  };
}

/** Lets pending promises and state updates settle. */
export async function settle(): Promise<void> {
  for (let i = 0; i < 5; i++) {
    await act(async () => {
      await Promise.resolve();
    });
  }
}

export async function typeInto(element: HTMLInputElement, value: string): Promise<void> {
  const descriptor = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value");
  act(() => {
    descriptor?.set?.call(element, value);
    element.dispatchEvent(new Event("input", { bubbles: true }));
  });
  await settle();
}

export async function click(element: Element): Promise<void> {
  act(() => {
    (element as HTMLElement).click();
  });
  await settle();
}

export async function submit(form: HTMLFormElement): Promise<void> {
  act(() => {
    form.requestSubmit();
  });
  await settle();
}

export function byLabel(container: HTMLElement, text: string): HTMLInputElement {
  const label = [...container.querySelectorAll("label")].find((node) => node.textContent === text);
  const id = label?.getAttribute("for");
  const input = id ? container.querySelector<HTMLInputElement>(`#${CSS.escape(id)}`) : null;
  if (!input) {
    throw new Error(`No field labelled "${text}"`);
  }
  return input;
}

export function byButton(container: HTMLElement, text: string | RegExp): HTMLButtonElement {
  const found = [...container.querySelectorAll("button")].find((node) =>
    typeof text === "string" ? node.textContent === text : text.test(node.textContent ?? ""),
  );
  if (!found) {
    throw new Error(`No button "${String(text)}"`);
  }
  return found;
}
