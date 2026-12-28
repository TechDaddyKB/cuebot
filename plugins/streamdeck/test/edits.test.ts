import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Edits } from "../src/pi/edits.js";

describe("Edits", () => {
	const saved: Record<string, unknown>[] = [];
	let edits: Edits;
	beforeEach(() => {
		vi.useFakeTimers();
		saved.length = 0;
		edits = new Edits((values) => saved.push(values));
		edits.receive({ host: "10.0.0.5" });
	});
	afterEach(() => void vi.useRealTimers());

	it("saves a paste at once and keeps the other fields", () => {
		edits.edit("token", "cb_1");
		edits.flush();
		expect(saved).toEqual([{ host: "10.0.0.5", token: "cb_1" }]);
	});

	it("saves typing once, after a pause", () => {
		for (const text of ["7", "74", "7475"]) edits.edit("port", text);
		expect(saved).toEqual([]);
		vi.advanceTimersByTime(1000);
		expect(saved).toEqual([{ host: "10.0.0.5", port: "7475" }]);
	});

	it("saves only what is new when asked, for Reconnect and a closing page", () => {
		expect(edits.flush()).toBe(false);
		edits.edit("token", "");   // an untouched empty field
		expect(edits.flush()).toBe(false);
		edits.edit("token", "cb_2");
		expect(edits.flush()).toBe(true);
		vi.advanceTimersByTime(1000);
		expect(saved).toHaveLength(1);
	});

	it("keeps an edit when the saved values arrive after it", () => {
		edits.edit("token", "cb_3");
		edits.receive({ host: "10.0.0.6", token: "" });
		expect(edits.values).toEqual({ host: "10.0.0.6", token: "cb_3" });
	});
});
