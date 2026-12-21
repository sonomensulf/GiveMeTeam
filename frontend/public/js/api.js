// Единственное место, где сайт обращается к серверу.
// Все адреса начинаются с /api: Nginx убирает этот префикс и передаёт запрос в ASP.NET.

// Ошибка сервера в формате {code, message}
export class ApiError extends Error {
  constructor(status, code, message) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

// Текст на случай, если сервер ответил без тела (например, 401 от [Authorize])
const FALLBACK = {
  401: "Войдите в аккаунт",
  403: "Недостаточно прав",
  404: "Не найдено",
  502: "Сервер недоступен. Проверьте, что backend запущен",
};

async function request(method, path, body) {
  const options = { method, credentials: "same-origin", headers: {} };
  if (body !== undefined) {
    options.headers["Content-Type"] = "application/json";
    options.body = JSON.stringify(body);
  }

  let response;
  try {
    response = await fetch("/api" + path, options);
  } catch {
    throw new ApiError(0, "network", "Нет связи с сервером");
  }

  const text = await response.text();
  let data = null;
  try { data = text ? JSON.parse(text) : null; } catch { /* не JSON */ }

  if (!response.ok) {
    throw new ApiError(
      response.status,
      data?.code ?? "error",
      data?.message ?? FALLBACK[response.status] ?? `Ошибка ${response.status}`);
  }
  return data;
}

// Собирает ?a=1&b=2, пропуская пустые значения
export function query(params) {
  const q = new URLSearchParams();
  for (const [key, value] of Object.entries(params))
    if (value !== null && value !== undefined && value !== "") q.set(key, value);
  const s = q.toString();
  return s ? "?" + s : "";
}

export const api = {
  get: (path) => request("GET", path),
  post: (path, body) => request("POST", path, body),
  patch: (path, body) => request("PATCH", path, body),
  delete: (path) => request("DELETE", path),
};
