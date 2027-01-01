import { afterEach, describe, expect, it, vi } from 'vitest';
import { api, ApiError, resetForTests } from './client';

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}

afterEach(() => {
  vi.unstubAllGlobals();
  resetForTests();
});

describe('api client', () => {
  it('sends the anti-forgery token on changes and gets a new one when it expired', async () => {
    const calls: { url: string; token: string | null }[] = [];
    let tokens = 0;
    let firstChange = true;
    vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
      const headers = (init.headers ?? {}) as Record<string, string>;
      calls.push({ url, token: headers['X-XSRF-TOKEN'] ?? null });
      if (url.endsWith('/antiforgery')) return json(200, { token: `t${++tokens}` });
      if (firstChange) {
        firstChange = false;
        return json(400, { title: 'Antiforgery', detail: 'expired' });
      }
      return new Response(null, { status: 204 });
    }));

    await api('POST', '/areas', { name: 'Hamra' });

    expect(calls.map((c) => c.url)).toEqual([
      '/api/v1/antiforgery', '/api/v1/areas', '/api/v1/antiforgery', '/api/v1/areas',
    ]);
    expect(calls[1].token).toBe('t1');
    expect(calls[3].token).toBe('t2');
  });

  it('throws the server message in Arabic, or a fallback', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json(403, { detail: 'هالعملية للمدير بس.' })));
    await expect(api('GET', '/users')).rejects.toEqual(new ApiError(403, 'هالعملية للمدير بس.'));

    vi.stubGlobal('fetch', vi.fn(async () => new Response('oops', { status: 500 })));
    await expect(api('GET', '/me')).rejects.toMatchObject({ status: 500, message: 'صار خطأ بالسيرفر. جرّب كمان شوي.' });
  });

  it('sends the Idempotency-Key when given', async () => {
    let seen: string | undefined;
    vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
      if (url.endsWith('/antiforgery')) return json(200, { token: 't' });
      seen = (init.headers as Record<string, string>)['Idempotency-Key'];
      return json(201, { id: 7 });
    }));
    const created = await api<{ id: number }>('POST', '/orders', {}, { idempotencyKey: 'k-1' });
    expect(created.id).toBe(7);
    expect(seen).toBe('k-1');
  });
});
