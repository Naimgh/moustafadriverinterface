import type { Problem } from './types';

/** An answer from the API that was not a success. `message` is ready to show (Arabic). */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

const XSRF_HEADER = 'X-XSRF-TOKEN';
let xsrfToken: string | null = null;

/** Anti-forgery token for every change. Ask again after login, setup and logout (the token is tied to the user). */
export async function refreshXsrf(): Promise<void> {
  const response = await send('GET', '/antiforgery');
  const body = (await response.json()) as { token: string };
  xsrfToken = body.token;
}

export function fallbackMessage(status: number): string {
  if (status === 401) return 'لازم تسجّل دخول.';
  if (status === 403) return 'هالعملية للمدير بس.';
  if (status === 404) return 'مش موجود.';
  if (status === 409) return 'في تعارض. حدّث الصفحة وجرّب مرّة تانية.';
  if (status === 429) return 'محاولات كتير. جرّب بعد دقيقة.';
  if (status >= 500) return 'صار خطأ بالسيرفر. جرّب كمان شوي.';
  return 'الطلب مش صحيح.';
}

async function send(method: string, path: string, body?: unknown, headers: Record<string, string> = {}): Promise<Response> {
  try {
    return await fetch(`/api/v1${path}`, {
      method,
      credentials: 'same-origin',
      headers: {
        Accept: 'application/json',
        ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
        ...headers,
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
  } catch {
    throw new ApiError(0, 'ما في اتصال بالسيرفر. تأكّد من الإنترنت وجرّب مرّة تانية.');
  }
}

async function readProblem(response: Response): Promise<Problem | null> {
  try {
    return (await response.clone().json()) as Problem;
  } catch {
    return null;
  }
}

export interface CallOptions {
  /** For creates: the same key on a retry means "the same request", so nothing is saved twice. */
  idempotencyKey?: string;
}

/** Calls /api/v1{path}. Throws ApiError with the server's Arabic message when it is not a success. */
export async function api<T>(method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE', path: string, body?: unknown, options: CallOptions = {}): Promise<T> {
  const changes = method !== 'GET';
  if (changes && xsrfToken === null) await refreshXsrf();

  const headers = (): Record<string, string> => ({
    ...(changes && xsrfToken ? { [XSRF_HEADER]: xsrfToken } : {}),
    ...(options.idempotencyKey ? { 'Idempotency-Key': options.idempotencyKey } : {}),
  });

  let response = await send(method, path, body, headers());

  // The anti-forgery token expired (e.g. the page was open for a long time): get a new one and try once more.
  if (changes && response.status === 400 && (await readProblem(response))?.title === 'Antiforgery') {
    await refreshXsrf();
    response = await send(method, path, body, headers());
  }

  if (!response.ok) {
    const problem = await readProblem(response);
    throw new ApiError(response.status, problem?.detail || fallbackMessage(response.status));
  }

  if (response.status === 204) return undefined as T;
  const type = response.headers.get('content-type') ?? '';
  return (type.includes('json') ? await response.json() : undefined) as T;
}

/** Sends files (multipart/form-data) to a POST endpoint, with the anti-forgery token. */
export async function upload<T>(path: string, form: FormData): Promise<T> {
  if (xsrfToken === null) await refreshXsrf();
  const post = () =>
    fetch(`/api/v1${path}`, {
      method: 'POST',
      credentials: 'same-origin',
      headers: { Accept: 'application/json', ...(xsrfToken ? { [XSRF_HEADER]: xsrfToken } : {}) },
      body: form,
    }).catch(() => {
      throw new ApiError(0, 'ما في اتصال بالسيرفر. تأكّد من الإنترنت وجرّب مرّة تانية.');
    });

  let response = await post();
  if (response.status === 400 && (await readProblem(response))?.title === 'Antiforgery') {
    await refreshXsrf();
    response = await post();
  }
  if (!response.ok) {
    const problem = await readProblem(response);
    throw new ApiError(response.status, problem?.detail || fallbackMessage(response.status));
  }
  return (await response.json()) as T;
}

/** Only for tests. */
export function resetForTests(): void {
  xsrfToken = null;
}
