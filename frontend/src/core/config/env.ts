/** Browser-safe settings only. Next.js replaces each literal `process.env.NEXT_PUBLIC_*` at build time. */
export const ENV = {
  // Same origin by default: the Next server forwards /api to the .NET API, so the session cookie is first-party.
  API_BASE_URL: process.env.NEXT_PUBLIC_API_BASE_URL ?? '/api/v1',
} as const;
