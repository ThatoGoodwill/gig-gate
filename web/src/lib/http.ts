type ApiProblem = { title?: string; detail?: string };

export async function requestJson<T>(
  input: RequestInfo | URL,
  init: RequestInit,
  fallbackMessage: string,
): Promise<T> {
  let response: Response;
  try {
    response = await fetch(input, init);
  } catch {
    throw new Error("The API could not be reached.");
  }

  const payload = await response.json().catch(() => null) as (T & ApiProblem) | null;
  if (!response.ok) {
    throw new Error(payload?.detail ?? payload?.title ?? fallbackMessage);
  }
  if (payload === null) throw new Error("The API returned an empty response.");
  return payload as T;
}
