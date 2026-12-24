// Paths are type-checked against schema.d.ts, generated from contracts/openapi.yaml (npm run gen:api).
import type { paths } from './schema';

export const API_URL: string = import.meta.env.VITE_API_URL ?? '';

let csrf = '';
export const setCsrf = (token: string) => { csrf = token; };

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message); }
}

type Options = {
  path?: Record<string, string | number>;
  query?: Record<string, string | number | undefined>;
  body?: unknown;
};

export function url(path: keyof paths, opts: Options = {}): string {
  let out: string = path;
  for (const [key, value] of Object.entries(opts.path ?? {})) out = out.replace(`{${key}}`, encodeURIComponent(value));
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(opts.query ?? {}))
    if (value !== undefined && value !== '') query.set(key, String(value));
  return API_URL + out + (query.size ? `?${query}` : '');
}

export async function api<T = any>(method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE', path: keyof paths, opts: Options = {}): Promise<T> {
  const headers: Record<string, string> = {};
  let body: BodyInit | undefined;
  if (opts.body instanceof FormData) body = opts.body;
  else if (opts.body !== undefined) {
    headers['content-type'] = 'application/json';
    body = JSON.stringify(opts.body);
  }
  if (method !== 'GET' && csrf) headers['x-csrf-token'] = csrf;
  const response = await fetch(url(path, opts), { method, headers, body, credentials: 'include' });
  if (!response.ok) {
    const detail = (await response.json().catch(() => null))?.detail;
    const message = Array.isArray(detail)
      ? detail.map((d) => `${d.loc?.at(-1)}: ${d.msg}`).join('; ')
      : detail ?? `Request failed (${response.status})`;
    throw new ApiError(response.status, message);
  }
  return (response.status === 204 ? undefined : await response.json()) as T;
}
