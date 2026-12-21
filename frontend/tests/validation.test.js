import { describe, it, expect } from "vitest";
import { emailError, passwordError, registerError, announcementError, messageError } from "../public/js/validation.js";

describe("почта и пароль", () => {
  it("принимает корректную почту", () => expect(emailError("test@example.com")).toBeNull());
  it.each(["Test@example.com", "test@", "test.example.com", ""])("отклоняет «%s»", (email) =>
    expect(emailError(email)).not.toBeNull());
  it("принимает пароль из 8 символов со спецсимволом", () => expect(passwordError("Abcdef1!")).toBeNull());
  it.each(["Ab1!", "Password123", "Пароль123"])("отклоняет «%s»", (p) => expect(passwordError(p)).not.toBeNull());
});

describe("регистрация", () => {
  const form = { nickname: "a", email: "a@b.ru", birth_date: "2000-01-01",
    password: "Password1!", password_repeat: "Password1!", country_id: "1" };
  it("пропускает верные данные", () => expect(registerError(form, "2026-01-01")).toBeNull());
  it("замечает несовпадение паролей", () =>
    expect(registerError({ ...form, password_repeat: "x" }, "2026-01-01")).toBe("Пароли не совпадают"));
  it("требует страну", () =>
    expect(registerError({ ...form, country_id: "" }, "2026-01-01")).toBe("Выберите страну"));
});

describe("объявление и сообщение", () => {
  const a = { game_id: 1, game_mode_id: 1, title: "t", description: "d", experience_level_id: 1,
    age_category_id: 1, language_ids: [1], max_participants: 5 };
  it("пропускает верные данные", () => expect(announcementError(a)).toBeNull());
  it.each([{ title: " " }, { title: "a".repeat(151) }, { language_ids: [] }, { max_participants: 11 }])(
    "отклоняет %o", (patch) => expect(announcementError({ ...a, ...patch })).not.toBeNull());
  it("ограничивает сообщение 2000 символами", () => {
    expect(messageError("a".repeat(2000))).toBeNull();
    expect(messageError("a".repeat(2001))).not.toBeNull();
  });
});
