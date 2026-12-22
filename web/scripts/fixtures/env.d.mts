export function supabasePort(): number;
export function apiPort(): number;
export function webPort(): number;
export function supabaseUrl(port?: number): string;
export function apiUrl(port?: number): string;
export function sessionCookieName(url?: string): string;
export function fixtureEnv(): {
    NEXT_PUBLIC_API_BASE_URL: string;
    NEXT_PUBLIC_SUPABASE_URL: string;
    NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY: string;
};
export function isAnonymousPath(pathname: string): boolean;
