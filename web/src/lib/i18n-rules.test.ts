import { ESLint } from "eslint";
import { describe, expect, it } from "vitest";

// The linted snippets are virtual files, so they are admitted through the default project.
const eslint = new ESLint({
  cwd: process.cwd(),
  overrideConfig: {
    languageOptions: {
      parserOptions: {
        projectService: {
          allowDefaultProject: ["src/app/*/x.tsx", "src/lib/x.ts", "src/lib/query/dashboard.ts"],
        },
      },
    },
  },
});

async function ruleIds(code: string, filePath = "src/app/[locale]/x.tsx"): Promise<string[]> {
  const [result] = await eslint.lintText(code, { filePath });
  return (result?.messages ?? []).flatMap((m) => (m.ruleId === null ? [] : [m.ruleId]));
}

const wrap = (jsx: string) => `export function X() {\n  return ${jsx};\n}\n`;

describe("no literal text in screens", () => {
  it("rejects text between tags", async () => {
    expect(await ruleIds(wrap("<p>Salut</p>"))).toContain("react/jsx-no-literals");
  });

  it("rejects a string expression child", async () => {
    expect(await ruleIds(wrap('<p>{"Salut"}</p>'))).toContain("react/jsx-no-literals");
  });

  it.each(["aria-label", "title", "placeholder", "alt"])("rejects a literal %s", async (name) => {
    expect(await ruleIds(wrap(`<input ${name}="Caută" />`))).toContain("no-restricted-syntax");
  });

  it("rejects a literal attribute given as an expression", async () => {
    expect(await ruleIds(wrap('<input placeholder={"Caută"} />'))).toContain(
      "no-restricted-syntax",
    );
  });

  it("allows the separator strings and a decorative empty alt", async () => {
    expect(await ruleIds(wrap("<span>·</span>"))).toEqual([]);
    expect(await ruleIds(wrap('<img src="/x.png" alt="" />'))).not.toContain(
      "no-restricted-syntax",
    );
  });

  it("allows an attribute that comes from a message", async () => {
    expect(
      await ruleIds(
        'export function X({ t }: { t: (k: string) => string }) {\n  return <input placeholder={t("a")} />;\n}\n',
      ),
    ).toEqual([]);
  });
});

describe("dates in the institution's zone", () => {
  it.each([
    "export const a = (d: Date) => d.toLocaleDateString();\n",
    "export const a = (d: Date) => d.toLocaleTimeString();\n",
    "export const a = (n: number) => n.toLocaleString();\n",
    'export const a = new Intl.DateTimeFormat("ro");\n',
    'export const a = new Intl.DateTimeFormat("ro", { hour: "2-digit" });\n',
  ])("rejects %s", async (code) => {
    expect(await ruleIds(code, "src/lib/x.ts")).toContain("no-restricted-syntax");
  });

  it("allows Intl.DateTimeFormat with a timeZone", async () => {
    const code =
      'export const a = (timeZone: string) => new Intl.DateTimeFormat("ro", { timeZone });\n';
    expect(await ruleIds(code, "src/lib/x.ts")).toEqual([]);
  });
});

describe("staleTime in query factories", () => {
  const factory = (value: string) =>
    `import { queryOptions } from "@tanstack/react-query";\nimport { staleTime } from "./resources";\nexport const q = () => queryOptions({ queryKey: ["x"], queryFn: () => Promise.resolve(1), staleTime: ${value} });\n`;

  it("allows staleTime.<key> inside src/lib/query", async () => {
    expect(
      await ruleIds(factory("staleTime.dashboard"), "src/lib/query/dashboard.ts"),
    ).not.toContain("no-restricted-syntax");
  });

  it("rejects a literal staleTime inside src/lib/query", async () => {
    expect(await ruleIds(factory("30_000"), "src/lib/query/dashboard.ts")).toContain(
      "no-restricted-syntax",
    );
  });

  it("rejects any staleTime outside src/lib/query", async () => {
    expect(await ruleIds(factory("staleTime.dashboard"), "src/lib/x.ts")).toContain(
      "no-restricted-syntax",
    );
  });
});
