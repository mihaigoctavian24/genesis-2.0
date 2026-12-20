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

  it("allows staleTime inside the registry", async () => {
    const [result] = await eslint.lintText("export const staleTime = { default: 1 } as const;\n", {
      filePath: "src/lib/query/resources.ts",
    });
    expect(result?.messages.filter((m) => m.ruleId === "no-restricted-syntax")).toEqual([]);
  });
});
