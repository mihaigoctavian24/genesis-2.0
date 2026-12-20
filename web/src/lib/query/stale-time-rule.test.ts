import { ESLint } from "eslint";
import { describe, expect, it } from "vitest";

const cwd = process.cwd();
// The linted snippets are virtual files, so they are admitted through the default project.
const eslint = new ESLint({
  cwd,
  overrideConfig: {
    languageOptions: {
      parserOptions: {
        projectService: {
          allowDefaultProject: ["src/app/*/x.tsx", "src/lib/query/resources.ts"],
        },
      },
    },
  },
});

const snippet = `
import { useQuery } from "@tanstack/react-query";
export function X() {
  return useQuery({ queryKey: ["x"], queryFn: async () => 1, staleTime: 1000 });
}
`;

describe("staleTime lint rule", () => {
  it("rejects an ad-hoc staleTime outside src/lib/query", async () => {
    const [result] = await eslint.lintText(snippet, { filePath: "src/app/[locale]/x.tsx" });
    const ids = result?.messages.map((m) => m.ruleId) ?? [];
    expect(ids).toContain("no-restricted-syntax");
  });

  async function restrictedMessages(code: string) {
    const [result] = await eslint.lintText(code, { filePath: "src/app/[locale]/x.tsx" });
    return result?.messages.filter((m) => m.ruleId === "no-restricted-syntax") ?? [];
  }

  it("rejects a string-keyed staleTime", async () => {
    expect(await restrictedMessages('export const o = { "staleTime": 1 };\n')).not.toEqual([]);
  });

  it.each([
    'import { useInfiniteQuery } from "@tanstack/react-query";\nexport const X = () => useInfiniteQuery({ queryKey: ["x"] });\n',
    'import { useSuspenseQueries } from "@tanstack/react-query";\nexport const X = () => useSuspenseQueries({ queries: [] });\n',
    'import type { QueryClient } from "@tanstack/react-query";\nexport const p = (c: QueryClient) => c.prefetchQuery({ queryKey: ["x"] });\n',
    'import type { QueryClient } from "@tanstack/react-query";\nexport const d = (c: QueryClient) => c.setQueryDefaults(["x"], {});\n',
  ])("rejects inline query options in %s", async (code) => {
    expect(await restrictedMessages(code)).not.toEqual([]);
  });

  it("allows destructuring staleTime from an object", async () => {
    expect(
      await restrictedMessages(
        "export function f(o: { staleTime: number }) {\n  const { staleTime } = o;\n  return staleTime;\n}\n",
      ),
    ).toEqual([]);
  });

  it("allows staleTime inside the registry", async () => {
    const [result] = await eslint.lintText("export const staleTime = { default: 1 } as const;\n", {
      filePath: "src/lib/query/resources.ts",
    });
    expect(result?.messages.filter((m) => m.ruleId === "no-restricted-syntax")).toEqual([]);
  });
});
