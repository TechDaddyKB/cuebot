import { describe, expect, it } from "vitest";
import { Pairing, pairingUrl, sameConnection } from "../src/pairing.js";

type Answer = { status: number; body: Record<string, unknown> };

function setup(answers: (Answer | Error)[]) {
	const seen = { posts: [] as [string, object][], shown: [] as string[], failed: [] as string[], tokens: [] as string[] };
	let time = 0;
	const pairing = new Pairing({
		post: async (url, body) => {
			seen.posts.push([url, body]);
			const answer = answers.length > 1 ? answers.shift()! : answers[0]!;
			if (answer instanceof Error) throw answer;
			return answer;
		},
		wait: async (ms) => void (time += ms),
		now: () => time,
		show: (m) => seen.shown.push(m),
		fail: (m) => seen.failed.push(m),
		done: (t) => void seen.tokens.push(t),
	});
	return { pairing, seen };
}

const asked: Answer = { status: 200, body: { request: "secret", number: "0042", expiresInSeconds: 120 } };
const state = (value: string, extra = {}): Answer => ({ status: 200, body: { state: value, ...extra } });

describe("Pairing", () => {
	it("shows the number, waits for the click and saves the token", async () => {
		const { pairing, seen } = setup([asked, state("waiting"), new Error("restarting"), state("allowed", { token: "cb_own" })]);
		await Promise.all([pairing.start({}), pairing.start({})]);   // a second click changes nothing
		expect(seen.shown).toEqual(["Click Allow in Cuebot if it shows the number 0042"]);
		expect(seen.posts).toHaveLength(4);
		expect(seen.posts[3]).toEqual(["http://127.0.0.1:7475/api/v1/pair/answer", { request: "secret" }]);
		expect(seen.tokens).toEqual(["cb_own"]);
		expect(seen.failed).toEqual([]);
	});

	it.each([
		[[asked, state("denied")], "not to allow"],
		[[asked, state("waiting")], "in time"],
		[[{ status: 404, body: {} }], "REST API is off"],
		[[asked, state("waiting"), { status: 404, body: {} }], "REST API is off"],
		[[asked, new Error("closed")], "stopped answering"],
		[[{ status: 401, body: {} }], "too old"],
		[[{ status: 429, body: { error: "Try again in 12 seconds." } }], "12 seconds"],
		[[Object.assign(new Error("fetch failed"), { cause: new Error("connect ECONNREFUSED 127.0.0.1:7475") })], "not running"],
	] as [(Answer | Error)[], string][])("says why it did not work (%#)", async (answers, text) => {
		const { pairing, seen } = setup(answers);
		await pairing.start({});
		expect(seen.failed.join()).toContain(text);
		expect(seen.tokens).toEqual([]);
	});

	it("keeps asking through a server error", async () => {
		const { pairing, seen } = setup([asked, { status: 503, body: {} }, state("allowed", { token: "cb_own" })]);
		await pairing.start({});
		expect(seen.tokens).toEqual(["cb_own"]);
	});

	it("stops without a word when another connection is entered meanwhile", async () => {
		const { pairing, seen } = setup([asked, state("allowed", { token: "cb_own" })]);
		const started = pairing.start({ port: "7475" });
		pairing.settingsChanged({ port: 7475 as never, token: " " });   // the same
		pairing.settingsChanged({ port: "8000", token: "typed" });
		await started;
		expect(seen.tokens).toEqual([]);
		expect(seen.failed).toEqual([]);
		expect(sameConnection({ host: " a " }, { host: "a", token: "" })).toBe(true);
	});

	it("asks only on this computer", () => {
		expect(pairingUrl({ host: "localhost", port: "7000" })).toBe("http://localhost:7000/api/v1/pair");
		expect(pairingUrl({ host: "::1" })).toBe("http://[::1]:7475/api/v1/pair");
		expect(() => pairingUrl({ host: "192.168.1.5" })).toThrow("on this computer");
		expect(() => pairingUrl({ port: "x" })).toThrow("port");
	});
});
