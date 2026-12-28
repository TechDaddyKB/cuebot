type Json = Record<string, unknown>;

/**
 * The connection fields. An edit is saved a moment after typing, or at once with flush (after a paste): the Stream Deck app closes
 * the page without a "change" event when another key is clicked, which lost a token that was only pasted.
 */
export class Edits {
	#saved: Json = {};
	#unsaved: Json = {};
	#timer: ReturnType<typeof setTimeout> | undefined;

	constructor(
		private readonly save: (values: Json) => void,
		private readonly delay = 400,
	) {}

	/** What the fields show: what is saved, with the edits on top. */
	get values(): Json {
		return { ...this.#saved, ...this.#unsaved };
	}

	/** The app sent the saved values. An edit that is not saved yet stays. */
	receive(saved: Json): void {
		this.#saved = saved;
	}

	edit(name: string, value: unknown): void {
		clearTimeout(this.#timer);
		if (value === (this.#saved[name] ?? "")) delete this.#unsaved[name];
		else this.#unsaved[name] = value;
		this.#timer = setTimeout(() => this.flush(), this.delay);
	}

	/** Saves what is not saved yet. False when there was nothing. */
	flush(): boolean {
		clearTimeout(this.#timer);
		if (Object.keys(this.#unsaved).length === 0) return false;
		this.#saved = this.values;
		this.#unsaved = {};
		this.save(this.#saved);
		return true;
	}
}
