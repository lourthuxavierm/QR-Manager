import path from 'node:path';
import { fileURLToPath } from 'node:url';

const dirname = path.dirname(fileURLToPath(import.meta.url));

// Server-only: never expose via NEXT_PUBLIC_*. Used to proxy same-origin /api/* to the .NET API.
const apiOrigin = (process.env.API_PROXY_TARGET || 'http://localhost:5280').replace(/\/+$/, '');

const isProd = process.env.NODE_ENV === 'production';

// Browser-reachable API origin when NEXT_PUBLIC_API_BASE_URL is absolute (default is same-origin /api/v1, covered by 'self').
let publicApiOrigin = '';
try {
  const base = process.env.NEXT_PUBLIC_API_BASE_URL;
  if (base && /^https?:\/\//i.test(base)) publicApiOrigin = new URL(base).origin;
} catch {
  /* ignore malformed value; 'self' still applies */
}

// Razorpay Standard Checkout: its script runs in our page and shows the payment form in a frame. Razorpay publishes no official
// list of hosts, so check the report-only violations in staging with test keys before enforcing the policy.
const razorpay = { script: 'https://checkout.razorpay.com', frame: 'https://api.razorpay.com https://checkout.razorpay.com', connect: 'https://api.razorpay.com https://checkout.razorpay.com https://lumberjack.razorpay.com' };

const cspDirectives = [
  "default-src 'self'",
  `connect-src 'self'${publicApiOrigin ? ` ${publicApiOrigin}` : ''} ${razorpay.connect}`,
  `frame-src 'self' ${razorpay.frame}`,
  "img-src 'self' data: blob:",
  "font-src 'self' data:",
  "style-src 'self' 'unsafe-inline'", // MUI/Emotion injects inline styles
  // TODO: move to nonce-based script-src; 'unsafe-inline' is needed now for Next inline bootstrap scripts.
  `script-src 'self' 'unsafe-inline' ${razorpay.script}${isProd ? '' : " 'unsafe-eval'"}`,
  "worker-src 'self' blob:",
  "object-src 'none'",
  "base-uri 'self'",
  "form-action 'self'",
  "frame-ancestors 'none'",
].join('; ');

// Report-only until staging shows no violations; then build with CSP_ENFORCE=true. Next reads it at build time.
const cspHeaderName = process.env.CSP_ENFORCE === 'true' ? 'Content-Security-Policy' : 'Content-Security-Policy-Report-Only';

const securityHeaders = [
  { key: 'X-Content-Type-Options', value: 'nosniff' },
  { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
  { key: 'X-Frame-Options', value: 'DENY' },
  { key: 'Permissions-Policy', value: 'camera=(), microphone=(), geolocation=(), payment=(self "https://api.razorpay.com" "https://checkout.razorpay.com")' },
  { key: cspHeaderName, value: cspDirectives },
  ...(isProd ? [{ key: 'Strict-Transport-Security', value: 'max-age=31536000; includeSubDomains' }] : []),
];

/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'standalone',
  reactStrictMode: true,
  poweredByHeader: false,
  turbopack: { root: dirname },
  async headers() {
    return [{ source: '/:path*', headers: securityHeaders }];
  },
  async rewrites() {
    // Same-origin /api keeps the session cookie first-party. The API sends no-store on its answers.
    return [{ source: '/api/:path*', destination: `${apiOrigin}/api/:path*` }];
  },
};

export default nextConfig;
