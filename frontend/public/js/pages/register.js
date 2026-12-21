// Регистрация + окно «Быстрый старт»
import { api, query } from "../api.js";
import { $, initNav, fillSelect, fillModes, showMessage, pageError } from "../ui.js";
import { registerError } from "../validation.js";

const form = $("#register-form");
const quick = $("#quick-start");
const quickForm = $("#quick-form");

async function openQuickStart() {
  const [games, levels] = await Promise.all([api.get("/games"), api.get("/experience-levels")]);
  fillSelect(quickForm.game_id, games, "Любая игра");
  fillSelect(quickForm.experience_level_id, levels, "Любой опыт");
  await fillModes(quickForm.game_mode_id, "", "Любой режим");
  quick.showModal();
}

async function main() {
  await initNav();
  fillSelect(form.country_id, await api.get("/countries"), "Выберите страну");

  quickForm.game_id.addEventListener("change", () =>
    fillModes(quickForm.game_mode_id, quickForm.game_id.value, "Любой режим").catch(pageError));
  quickForm.addEventListener("submit", (event) => {
    event.preventDefault();
    location.href = "index.html" + query({
      game_id: quickForm.game_id.value,
      game_mode_id: quickForm.game_mode_id.value,
      experience_level_id: quickForm.experience_level_id.value,
    });
  });
  $("#quick-close").addEventListener("click", () => quick.close());
  quick.addEventListener("close", () => { location.href = "index.html"; });

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const box = $("#form-message");
    const data = Object.fromEntries(new FormData(form));
    const error = registerError(data);
    if (error) return showMessage(box, error);

    const button = form.querySelector("button");
    button.disabled = true;
    try {
      await api.post("/auth/register", {
        nickname: data.nickname,
        email: data.email,
        birth_date: data.birth_date,
        password: data.password,
        country_id: Number(data.country_id),
      });
      // сервер не входит в аккаунт сам, поэтому делаем это отдельным запросом
      await api.post("/auth/login", { email: data.email, password: data.password });
      showMessage(box, "Аккаунт создан", "success");
      await initNav();
      await openQuickStart();
    } catch (e) {
      showMessage(box, e.message);
      button.disabled = false;
    }
  });
}

main().catch(pageError);
