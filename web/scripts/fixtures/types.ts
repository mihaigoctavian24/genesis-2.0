// The shapes of the fixture data files (scripts/fixtures/data/*.ts). Only `import type` reaches these files, so
// Node can run them by stripping the types.

/** What a route function can look at: the matched path parameters, the query and who asks. */
export interface FixtureContext {
  params: Record<string, string>;
  query: URLSearchParams;
  /** The test user, from the `fixture_user` claim of the bearer token (`sg` when there is none). */
  user: string;
  /** The active scenario (`X-Fixture-Scenario` header, `fixture_scenario` cookie or `POST /__scenario`), or null. */
  scenario: string | null;
}

export interface FixtureRoute {
  method: "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
  /** The path with `{name}` segments for parameters, for example `/api/v1/faculties/{id}`. */
  path: string;
  status?: number;
  /** The JSON of the answer, or a function of the request. */
  body?: unknown | ((context: FixtureContext) => unknown);
  /** A fixed ETag; by default one is derived from the body of every GET 200. `false` sends none. */
  etag?: string | false;
  /** Only for this test user. */
  user?: string;
  /** Only while this scenario is active (`error500`, `empty`...). */
  scenario?: string;
  /** True for the endpoints that need no bearer token. */
  public?: boolean;
}

/** Changes the body of a route other files own (the shared `/me`, `/faculties`), after the base routes are chosen. */
export interface FixtureExtension {
  method: FixtureRoute["method"];
  path: string;
  /** Applies to this user only; every user when absent. */
  user?: string;
  apply(body: unknown, context: FixtureContext): unknown;
}

export interface FixtureModule {
  routes?: FixtureRoute[];
  extend?: FixtureExtension[];
}
