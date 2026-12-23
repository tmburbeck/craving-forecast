// Passes every /api request on to the Salus API on Azure. The web app and the API then share one address, so the
// sign-in cookie works exactly as it does when the API serves the web app itself. Everything outside /api is a
// static file, which Cloudflare serves without running this.
export async function onRequest({ request, env }) {
  if (!env.API_ORIGIN) return unavailable();

  const from = new URL(request.url);
  const to = new URL(from.pathname + from.search, env.API_ORIGIN);

  const headers = new Headers(request.headers);
  headers.delete('Host');
  // The API limits sign-in attempts per visitor, but sees Cloudflare's address instead of theirs. It believes this
  // header only when the key matches, so nobody can dodge the limit by calling the API directly with a made-up one.
  headers.delete('X-Salus-Client-IP');
  headers.delete('X-Salus-Proxy-Key');
  const visitor = request.headers.get('CF-Connecting-IP');
  if (env.PROXY_KEY && visitor) {
    headers.set('X-Salus-Client-IP', visitor);
    headers.set('X-Salus-Proxy-Key', env.PROXY_KEY);
  }

  const hasBody = request.method !== 'GET' && request.method !== 'HEAD';
  let response;
  try {
    response = await fetch(to, {
      method: request.method,
      headers,
      body: hasBody ? await request.arrayBuffer() : undefined,
      redirect: 'manual',
    });
  } catch {
    return unavailable();
  }

  // The API never answers with a web page. Azure does when it has stopped the app ("403 Site Disabled").
  if (response.status >= 400 && (response.headers.get('Content-Type') ?? '').includes('text/html')) return unavailable();
  return response;
}

function unavailable() {
  return new Response(
    JSON.stringify({ title: 'Salus is resting', detail: "Salus can't be reached right now. Please try again later.", status: 503 }),
    { status: 503, headers: { 'Content-Type': 'application/problem+json', 'Cache-Control': 'no-store' } });
}
