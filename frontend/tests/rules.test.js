import { describe, it, expect } from "vitest";
import { userState, applyBlockReason, activateBlockReason } from "../public/js/rules.js";
import { fromServer, onlyNewer } from "../public/js/chat-logic.js";

const free = { hasActiveAnnouncement: false, inGroup: false, pendingCount: 0 };
const open = { id: 1, status: "open" };
const app = (status, id = 1) => ({ status, announcement: { id } });

describe("доступность действий", () => {
  it("считает состояние пользователя", () =>
    expect(userState([{ status: "full" }], [app("accepted"), app("pending", 2)]))
      .toEqual({ hasActiveAnnouncement: true, inGroup: true, pendingCount: 1 }));
  it("свободный пользователь может подать заявку", () =>
    expect(applyBlockReason(free, open, [])).toBeNull());
  it("после rejected нельзя, после withdrawn можно", () => {
    expect(applyBlockReason(free, open, [app("rejected")])).not.toBeNull();
    expect(applyBlockReason(free, open, [app("withdrawn")])).toBeNull();
  });
  it.each([{ inGroup: true }, { hasActiveAnnouncement: true }, { pendingCount: 5 }])("блокирует при %o", (patch) =>
    expect(applyBlockReason({ ...free, ...patch }, open, [])).not.toBeNull());
  it("участник группы не может активировать объявление", () =>
    expect(activateBlockReason({ ...free, inGroup: true })).not.toBeNull());
});

describe("чат", () => {
  it("разворачивает порядок и не меняет исходный массив", () => {
    const items = [{ id: 3 }, { id: 2 }];
    expect(fromServer(items)).toEqual([{ id: 2 }, { id: 3 }]);
    expect(items[0].id).toBe(3);
  });
  it("отбрасывает дубли", () => expect(onlyNewer([{ id: 2 }, { id: 3 }], 2)).toEqual([{ id: 3 }]));
});
