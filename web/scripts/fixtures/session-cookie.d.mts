export type FixtureUserName = "sg" | "sf" | "admin" | "teacher" | "student" | "dean" | "norole";
export const TEST_USERS: Record<FixtureUserName, { id: string; email: string }>;
export interface FixtureKey {
    kid: string;
    privateKeyPem: string;
    jwk: Record<string, unknown>;
}
export interface MintOptions {
    user?: FixtureUserName;
    key?: FixtureKey;
    aal?: "aal1" | "aal2";
    supabase?: string;
    now?: number;
}
export function keyFilePath(port?: number): string;
export function generateFixtureKey(): FixtureKey;
export function readKey(path?: string): FixtureKey;
export function mintSession(
    options?: MintOptions,
): Record<string, unknown> & { access_token: string };
/** The `[name, value]` pairs of the session cookie, split into chunks of 3180 characters when long. */
export function sessionCookies(options?: MintOptions): [string, string][];
export function decodeSessionCookies(cookies: [string, string][], name?: string): unknown;
