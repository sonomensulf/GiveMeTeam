// Создание объявления
import { api } from "../api.js";
import { $, initNav, showMessage, pageError } from "../ui.js";
import { prepareForm, readForm } from "../announcement-form.js";
import { announcementError } from "../validation.js";
import { userState, activateBlockReason } from "../rules.js";

const form = $("#announcement-form");

async function main() {
  await initNav({ requireAuth: true });
  await prepareForm(form);

  const [mine, applications] = await Promise.all([api.get("/me/announcements"), api.get("/me/applications")]);
  const blocked = activateBlockReason(userState(mine, applications));
  if (blocked) {
    // активным создать нельзя, но неактивным можно
    form.status.value = "closed";
    form.status.querySelector("[value=open]").disabled = true;
    showMessage($("#status-hint"), `${blocked}. Можно создать только неактивное объявление.`, "info");
  }

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const data = { ...readForm(form), status: form.status.value };
    const error = announcementError(data);
    if (error) return showMessage($("#form-message"), error);

    const button = form.querySelector("button");
    button.disabled = true;
    try {
      const created = await api.post("/announcements", data);
      location.href = `announcement.html?id=${created.id}`;
    } catch (e) {
      showMessage($("#form-message"), e.message);
      button.disabled = false;
    }
  });
}

main().catch(pageError);
