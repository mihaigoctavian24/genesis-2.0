const base = process.env.BASE_URL ?? "http://localhost:3000";
const failures = [];

async function get(path) {
  return fetch(new URL(path, base), { redirect: "manual" });
}

async function check(name, fn) {
  try {
    await fn();
    console.log(`ok   ${name}`);
  } catch (error) {
    failures.push(`${name}: ${error instanceof Error ? error.message : String(error)}`);
    console.error(`FAIL ${name}`);
  }
}

function expect(condition, message) {
  if (!condition) {
    throw new Error(message);
  }
}

await check("/manifest.webmanifest", async () => {
  const res = await get("/manifest.webmanifest");
  expect(res.status === 200, `status ${res.status}`);
  const manifest = await res.json();
  expect(typeof manifest.start_url === "string", "missing start_url");
  expect(Array.isArray(manifest.icons) && manifest.icons.length >= 2, "fewer than 2 icons");
});

await check("/serwist/sw.js", async () => {
  const res = await get("/serwist/sw.js");
  expect(res.status === 200, `status ${res.status}`);
  expect(res.headers.get("service-worker-allowed") === "/", "Service-Worker-Allowed is not /");
});

await check("/ro/~offline CSP allows the service worker", async () => {
  const res = await get("/ro/~offline");
  expect(res.status === 200, `status ${res.status}`);
  const csp = res.headers.get("content-security-policy-report-only") ?? "";
  expect(csp.includes("worker-src 'self'"), "CSP report-only lacks worker-src 'self'");
});

if (failures.length > 0) {
  console.error(`\nPWA smoke check failed against ${base}:\n- ${failures.join("\n- ")}`);
  process.exit(1);
}
console.log(`\nPWA smoke check passed against ${base}`);
