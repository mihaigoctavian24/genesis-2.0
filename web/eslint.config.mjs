import nextVitals from "eslint-config-next/core-web-vitals";
import nextTs from "eslint-config-next/typescript";
import { defineConfig, globalIgnores } from "eslint/config";
import react from "eslint-plugin-react";
import tseslint from "typescript-eslint";

const STALE_TIME = [
  {
    // Identifier and string keys; destructuring patterns (`const { staleTime } = x`) are reads, not declarations.
    selector:
      "Property:not(ObjectPattern > Property):matches([key.name='staleTime'], [key.value='staleTime'])",
    message: "staleTime is declared only in src/lib/query/resources.ts (ADR-0015)",
  },
];

const STALE_TIME_LITERAL = [
  {
    selector:
      "Property:not(ObjectPattern > Property):matches([key.name='staleTime'], [key.value='staleTime']):not([value.type='MemberExpression'])",
    message:
      "staleTime comes from staleTime.<key> in src/lib/query/resources.ts, never a literal (ADR-0015)",
  },
];

const INLINE_QUERY = [
  {
    // Hooks and client methods that take inline query options instead of a factory from src/lib/query.
    selector:
      "CallExpression:matches([callee.name=/^use(Suspense)?(Infinite)?Quer(y|ies)$/], [callee.property.name=/^(prefetch|fetch|ensure)(Infinite)?Query(Data)?$|^setQueryDefaults$/]) > ObjectExpression",
    message: "use a query option factory from src/lib/query",
  },
];

// Dates, times and numbers go through next-intl in the institution's zone (src/lib/format), never the device's.
const LOCALE_FORMATS = [
  {
    selector: "CallExpression[callee.property.name=/^toLocale(Date|Time)?String$/]",
    message: "use the next-intl formatter (src/lib/format), not toLocale*String (D-14)",
  },
  {
    selector:
      ":matches(NewExpression, CallExpression)[callee.object.name='Intl'][callee.property.name='DateTimeFormat']:not(:has(Property[key.name='timeZone']))",
    message: "Intl.DateTimeFormat needs an explicit timeZone (INSTITUTION_TIME_ZONE, D-43)",
  },
];

// Text attributes read by people (and screen readers) are translated like any other text.
const TEXT_ATTRIBUTE = "JSXAttribute[name.name=/^(aria-label|title|placeholder|alt)$/]";
const LITERAL_ATTRIBUTES = [
  `${TEXT_ATTRIBUTE}[value.type='Literal'][value.value!='']`,
  `${TEXT_ATTRIBUTE}[value.type='JSXExpressionContainer'][value.expression.type='Literal'][value.expression.value!='']`,
  `${TEXT_ATTRIBUTE}[value.type='JSXExpressionContainer'][value.expression.type='TemplateLiteral'][value.expression.expressions.length=0]`,
].map((selector) => ({
  selector,
  message: "put the text in messages/<locale>/<Namespace>.json and use t(...) (D-14)",
}));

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
    // Everywhere under src, except the query registry and its factories (they declare staleTime themselves).
    files: ["src/**/*.{ts,tsx}"],
    ignores: ["src/lib/query/**"],
    rules: { "no-restricted-syntax": ["error", ...STALE_TIME, ...INLINE_QUERY, ...LOCALE_FORMATS] },
  },
  {
    // Factories next to the registry may read `staleTime.<key>`, never a literal.
    files: ["src/lib/query/**/*.ts"],
    ignores: ["src/lib/query/resources.ts"],
    rules: { "no-restricted-syntax": ["error", ...STALE_TIME_LITERAL, ...LOCALE_FORMATS] },
  },
  {
    files: ["src/lib/query/resources.ts"],
    rules: { "no-restricted-syntax": ["error", ...LOCALE_FORMATS] },
  },
  {
    // Screens and components carry no literal text: it lives in messages/<locale>/<Namespace>.json (D-14).
    files: ["src/app/**/*.tsx", "src/components/**/*.tsx"],
    ignores: ["**/*.test.tsx"],
    plugins: { react },
    rules: {
      "react/jsx-no-literals": [
        "error",
        {
          noStrings: true,
          allowedStrings: ["·", "—", "/", "%", ":", ",", "×", "+", "−"],
          ignoreProps: true,
        },
      ],
      "no-restricted-syntax": [
        "error",
        ...STALE_TIME,
        ...INLINE_QUERY,
        ...LOCALE_FORMATS,
        ...LITERAL_ATTRIBUTES,
      ],
    },
  },
  {
    // Playwright fixtures hand the test a value with `use(...)`, which the React hooks rules mistake for a hook.
    files: ["e2e/**/*.ts"],
    rules: { "react-hooks/rules-of-hooks": "off" },
  },
  globalIgnores([".next/**", "out/**", "build/**", "next-env.d.ts", "src/lib/api/schema.d.ts"]),
]);
