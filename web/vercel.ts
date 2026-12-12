const backend = process.env.STOCKPILOT_API_ORIGIN;
if (!backend) throw new Error('Set STOCKPILOT_API_ORIGIN to the Render HTTPS origin.');
const origin = new URL(backend);
if (origin.protocol !== 'https:' || origin.origin !== backend ||
    !origin.hostname.endsWith('.onrender.com')) {
  throw new Error('Use the Render HTTPS origin without a path or trailing slash.');
}

export const config = {
  framework: 'vite',
  outputDirectory: 'dist',
  rewrites: [
    { source: '/api/:path*', destination: backend + '/api/:path*' },
    { source: '/health', destination: backend + '/health' },
    { source: '/((?!assets/|mark\\.svg$).*)', destination: '/index.html' },
  ],
};
