import { friendlyError } from "./client.js";
import { DEFAULT_HOST, DEFAULT_PORT, type GlobalSettings } from "./protocol.js";

type Answer = { status: number; body: Record<string, unknown> };

export type PairingDeps = {
	/** Posts JSON to Cuebot; rejects when it cannot be reached. */
	post: (url: string, body: object) => Promise<Answer>;
	wait: (ms: number) => Promise<void>;
	now: () => number;
	/** What the settings page shows while the streamer has to click in Cuebot. */
	show: (message: string) => void;
	fail: (message: string) => void;
	/** The token Cuebot made for this plugin. */
	done: (token: string) => Promise<void> | void;
};

const LOCAL = ["127.0.0.1", "localhost", "::1", "[::1]"];

/**
 * Connects without copying the API token: asks Cuebot, shows the number to compare, and waits until the streamer clicks
 * Allow in Cuebot. Cuebot only takes this from its own computer.
 */
export class Pairing {
	#running = false;

	constructor(private readonly deps: PairingDeps) {}

	async start(settings: GlobalSettings): Promise<void> {
		if (this.#running) return;
		this.#running = true;
		try {
			await this.#run(settings);
		} catch (error) {
			this.deps.fail(error instanceof Error ? error.message : String(error));
		} finally {
			this.#running = false;
		}
	}

	async #run(settings: GlobalSettings): Promise<void> {
		const base = pairingUrl(settings);
		const asked = await this.deps.post(base, {}).catch((error: Error) => {
			throw new Error(friendlyError((error.cause as Error | undefined) ?? error));
		});
		const { request, number, expiresInSeconds } = asked.body;
		if (asked.status !== 200 || typeof request !== "string") throw new Error(refusal(asked));
		this.deps.show(`Click Allow in Cuebot if it shows the number ${String(number)}`);
		const end = this.deps.now() + (Number(expiresInSeconds) || 120) * 1000;
		while (this.deps.now() < end) {
			await this.deps.wait(1000);
			const answer = await this.deps.post(`${base}/answer`, { request }).catch(() => null);   // Cuebot restarts its server: ask again
			if (!answer || answer.body.state === "waiting") continue;
			if (answer.body.state === "allowed" && typeof answer.body.token === "string") return void (await this.deps.done(answer.body.token));
			if (answer.body.state === "denied") throw new Error("Cuebot was told not to allow this. Click Connect to ask again.");
			break;
		}
		throw new Error("Nobody clicked Allow in Cuebot in time. Click Connect to ask again.");
	}
}

/** The address to ask. Only on this computer: from another one the token has to be typed. */
export function pairingUrl(settings: GlobalSettings): string {
	const host = (settings.host ?? "").toString().trim() || DEFAULT_HOST;
	const port = Number((settings.port ?? "").toString().trim() || DEFAULT_PORT);
	if (!LOCAL.includes(host.toLowerCase())) throw new Error("Connect works when Cuebot runs on this computer. Otherwise paste the API token from Cuebot's Stream Deck page.");
	if (!Number.isInteger(port) || port < 1 || port > 65535) throw new Error("The port is not valid");
	return `http://${host === "::1" ? "[::1]" : host}:${port}/api/v1/pair`;
}

function refusal(answer: Answer): string {
	if (answer.status === 404) return "Cuebot's REST API is off (turn it on on Cuebot's Stream Deck page)";
	if (answer.status === 401) return "This Cuebot is too old for Connect. Update it, or paste the API token from its Stream Deck page.";
	return typeof answer.body.error === "string" ? answer.body.error : `Cuebot answered with error ${answer.status}`;
}

