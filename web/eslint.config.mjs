import nextVitals from "eslint-config-next/core-web-vitals";
import nextTs from "eslint-config-next/typescript";
import { defineConfig, globalIgnores } from "eslint/config";
import react from "eslint-plugin-react";
import tseslint from "typescript-eslint";

export default defineConfig([
  ...nextVitals,
  ...nextTs,
  {
    files: ["src/**/*.{ts,tsx}"],
    extends: [tseslint.configs.recommendedTypeChecked],
    languageOptions: {
      parserOptions: {
        projectService: true,
        tsconfigRootDir: import.meta.dirname,
      },
    },
    plugins: { react },
    rules: {
      "react/no-danger": "error",
    },
  },
  {
    files: ["src/**/*.{ts,tsx}"],
    ignores: ["src/lib/query/**"],
    rules: {
      "no-restricted-syntax": [
        "error",
        {
          // Identifier and string keys; destructuring patterns (`const { staleTime } = x`) are reads, not declarations.
          selector:
            "Property:not(ObjectPattern > Property):matches([key.name='staleTime'], [key.value='staleTime'])",
          message: "staleTime is declared only in src/lib/query/resources.ts (ADR-0015)",
        },
        {
          // Hooks and client methods that take inline query options instead of a factory from src/lib/query.
          selector:
            "CallExpression:matches([callee.name=/^use(Suspense)?(Infinite)?Quer(y|ies)$/], [callee.property.name=/^(prefetch|fetch|ensure)(Infinite)?Query(Data)?$|^setQueryDefaults$/]) > ObjectExpression",
          message: "use a query option factory from src/lib/query",
        },
      ],
    },
  },
  globalIgnores([".next/**", "out/**", "build/**", "next-env.d.ts", "src/lib/api/schema.d.ts"]),
]);
