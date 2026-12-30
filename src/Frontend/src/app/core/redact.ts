const SECRETS = ['password', 'token'];

/** A copy of a request or response body without passwords and tokens, safe to show on a screen. */
export function redact(body: unknown): unknown {
  if (Array.isArray(body)) return body.map(redact);
  if (body && typeof body === 'object') {
    return Object.fromEntries(Object.entries(body).map(([key, value]) => [key, SECRETS.includes(key) && value ? '•••' : redact(value)]));
  }
  return body;
}
