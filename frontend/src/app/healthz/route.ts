// Liveness probe for the container and Azure. Outside /api so it never reaches the .NET API rewrite.
// Returns no build, environment or tenant data.
export const dynamic = 'force-dynamic';

export function GET() {
  return new Response('ok', {
    status: 200,
    headers: { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' },
  });
}
