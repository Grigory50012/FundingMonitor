import { apiClient } from "../../src/shared/api/client.ts";

/** Answers every GET with `response` and records the path and the query parameters. */
export function answer(t, response) {
  const requests = [];
  t.mock.method(apiClient, "get", async (url, options) => {
    const { pathname, searchParams } = new URL(url, "http://api");
    requests.push({ path: pathname, params: Object.fromEntries(searchParams), options });
    return { status: 200, ...response };
  });
  return requests;
}
