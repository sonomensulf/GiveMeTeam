// Вход
import { api } from "../api.js";
import { $, initNav, showMessage, pageError, param } from "../ui.js";
import { emailError } from "../validation.js";

const form = $("#login-form");

async function main() {
  await initNav();
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const box = $("#form-message");
    const email = form.email.value.trim();
    const error = emailError(email) ?? (form.password.value ? null : "Укажите пароль");
    if (error) return showMessage(box, error);
    try {
      await api.post("/auth/login", { email, password: form.password.value });
      // переходим только на свои страницы, чужой адрес из ?next= игнорируем
      const next = param("next");
      location.href = /^[a-z]+\.html(\?[\w=&-]*)?$/.test(next ?? "") ? next : "index.html";
    } catch (e) { showMessage(box, e.message); }
  });
}

main().catch(pageError);
