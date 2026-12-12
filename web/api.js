export async function request(path, { method = 'GET', data, signal } = {}) {
  let response;
  try {
    response = await fetch('/api' + path, {
      method,
      signal,
      headers: data === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: data === undefined ? undefined : JSON.stringify(data),
    });
  } catch (error) {
    if (error.name === 'AbortError') throw error;
    throw new Error('Unable to reach the StockPilot API.');
  }

  if (response.status === 204) return null;
  const payload = response.headers.get('content-type')?.includes('json') ? await response.json() : null;
  if (!response.ok || payload === null) {
    const error = new Error(payload?.detail || payload?.title ||
      (response.status === 401 ? 'Sign in to continue.' : 'StockPilot could not complete the request.'));
    error.status = response.status;
    throw error;
  }
  return payload;
}
