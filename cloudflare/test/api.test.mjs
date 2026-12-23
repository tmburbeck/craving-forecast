import { test, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import { onRequest } from '../functions/api/[[path]].js';

const env = { API_ORIGIN: 'https://api.example.net', PROXY_KEY: 'secret' };
const realFetch = globalThis.fetch;
afterEach(() => { globalThis.fetch = realFetch; });

function answerWith(response) {
  const calls = [];
  globalThis.fetch = async (url, init) => { calls.push({ url: String(url), ...init }); return response; };
  return calls;
}

test('passes the path, query, method, body and cookies to the API, and its cookies back', async () => {
  const calls = answerWith(new Response('{}', { headers: { 'Set-Cookie': 'salus.auth=1; path=/' } }));
  const response = await onRequest({ env, request: new Request('https://salus.example.org/api/auth/login?useCookies=true',
    { method: 'POST', body: '{"a":1}', headers: { Cookie: 'x=1' } }) });
  assert.equal(calls[0].url, 'https://api.example.net/api/auth/login?useCookies=true');
  assert.equal(calls[0].method, 'POST');
  assert.equal(new TextDecoder().decode(calls[0].body), '{"a":1}');
  assert.equal(calls[0].headers.get('Cookie'), 'x=1');
  assert.equal(response.headers.get('Set-Cookie'), 'salus.auth=1; path=/');
});

test("sends the visitor's real address, never one they made up", async () => {
  const calls = answerWith(new Response('{}'));
  const made_up = { 'X-Salus-Client-IP': '9.9.9.9', 'X-Salus-Proxy-Key': 'guess' };
  await onRequest({ env, request: new Request('https://s.example/api/me', { headers: { ...made_up, 'CF-Connecting-IP': '203.0.113.7' } }) });
  assert.equal(calls[0].headers.get('X-Salus-Client-IP'), '203.0.113.7');
  assert.equal(calls[0].headers.get('X-Salus-Proxy-Key'), 'secret');
  await onRequest({ env: { API_ORIGIN: env.API_ORIGIN }, request: new Request('https://s.example/api/me', { headers: made_up }) });
  assert.equal(calls[1].headers.get('X-Salus-Client-IP'), null);
  assert.equal(calls[1].headers.get('X-Salus-Proxy-Key'), null);
});

test("turns the host's error page into a plain 503, and leaves the API's own errors alone", async () => {
  answerWith(new Response('<html>', { status: 403, headers: { 'Content-Type': 'text/html' } }));
  assert.equal((await onRequest({ env, request: new Request('https://s.example/api/me') })).status, 503);
  answerWith(new Response('', { status: 401 }));
  assert.equal((await onRequest({ env, request: new Request('https://s.example/api/me') })).status, 401);
});
