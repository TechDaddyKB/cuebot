import { describe, expect, it } from "vitest";
import { sortedNames } from "../ui/pages/names.js";

describe("sortedNames", () => {
  it("orders names alphabetically whatever their case, each once", () => {
    expect(sortedNames(["Zebra", "obs", "Alerts", "obs", "", "Ägypten"])).toEqual(["", "Ägypten", "Alerts", "obs", "Zebra"]);
  });
});
