/**
 * Error body of the API (RFC 9457 ProblemDetails): invalid query parameters come in
 * `errors` under the parameter's name, other failures carry only `title`.
 */
type ProblemDetailsLike = {
  title?: unknown;
  detail?: unknown;
  errors?: unknown;
};

type ApiErrorLike = {
  message?: unknown;
  response?: { data?: ProblemDetailsLike };
};

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null;

const text = (value: unknown) =>
  typeof value === "string" && value.trim().length > 0 ? value : null;

function firstValidationMessage(errors: unknown): string | null {
  if (!isObject(errors)) return null;
  for (const messages of Object.values(errors)) {
    if (Array.isArray(messages)) {
      const message = messages.map(text).find((item) => item !== null);
      if (message) return message;
    }
  }
  return null;
}

export function getApiErrorMessage(error: unknown, fallback: string): string {
  if (!isObject(error)) return fallback;

  const candidate = error as ApiErrorLike;
  const problem = isObject(candidate.response?.data) ? candidate.response.data : undefined;
  return firstValidationMessage(problem?.errors)
    ?? text(problem?.detail)
    ?? text(problem?.title)
    ?? text(candidate.message)
    ?? fallback;
}
