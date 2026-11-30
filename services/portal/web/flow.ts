// The loader's sign-in steps that need no page or network: reading the invite link, PKCE, the state carried through
// the provider's redirect, and where the relay is. docs/design/MOD_PORTAL_PLAN.md, section 4.

import { base64Url, type Bytes } from "../src/crypto.js";

const RELAY_ID = /^[a-z2-7]{32}$/;
const FINGERPRINT = /^[A-Za-z0-9_-]{43}$/;
const INVITE = /^[A-Za-z0-9_-]{43}$/;

/** What an invite link (or a saved device) points at. Everything comes from the URL fragment, which no server sees. */
export interface Target {
  relay: string;
  fingerprint: string;
  invite?: string;
}

/** Reads `#i=<invite>&r=<relay id>&k=<fingerprint>`; null when the fragment is not a valid invite link. */
export function parseInvite(hash: string): Target | null {
  const p = new URLSearchParams(hash.replace(/^#/, ""));
  const relay = p.get("r") ?? "";
  const fingerprint = p.get("k") ?? "";
  const invite = p.get("i") ?? "";
  if (!RELAY_ID.test(relay) || !FINGERPRINT.test(fingerprint)) return null;
  if (invite && !INVITE.test(invite)) return null;
  return invite ? { relay, fingerprint, invite } : { relay, fingerprint };
}

/** A provider as Cuebot describes it (`providers`): the authorize URL lacks only state and the PKCE challenge or the nonce. */
export interface Provider {
  id: string;
  name: string;
  authorize: string;
  pkce: boolean;
  /** "id_token" when Cuebot wants an ID token in the fragment instead of a code (older ones never do). */
  flow?: string;
  /** Cuebot's one-time value for an ID-token sign-in. */
  nonce?: string;
}

/** What this loader tells Cuebot it can do (`providers`). */
export const FLOWS = ["id_token"];

/** What survives the trip to the provider and back, in sessionStorage. */
export interface PendingSignIn extends Target {
  provider: string;
  state: string;
  verifier: string;
  /** Set for an ID-token sign-in: Cuebot's one-time value. Without it the provider answers with a code. */
  nonce?: string;
}

export function random(bytes = 32): string {
  return base64Url(crypto.getRandomValues(new Uint8Array(bytes)) as Bytes);
}

export function challenge(verifier: string): Promise<string> {
  return sha256(verifier);
}

async function sha256(text: string): Promise<string> {
  return base64Url(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text))));
}

/**
 * The nonce the provider puts in the ID token: Cuebot's one-time value tied to the Cuebot this device pinned, the
 * provider, the invite and the verifier only this tab knows (PortalNonces.Bind in Cuebot, the same in the phone apps).
 */
export function signInNonce(p: PendingSignIn): Promise<string> {
  return sha256(["cuebot-portal-signin-v1", p.fingerprint, p.provider, p.nonce ?? "", p.verifier, p.invite ?? ""].join("\n"));
}

/** Cuebot's one-time value when this provider signs in with an ID token. */
export function idTokenNonce(provider: Provider): string | undefined {
  return provider.flow === "id_token" && provider.nonce ? provider.nonce : undefined;
}

/** Only the provider pages Cuebot may send a mod to. */
const PROVIDER_HOSTS = new Set(["accounts.google.com", "id.twitch.tv", "discord.com"]);

/** The address to send the mod to; throws when Cuebot named a page that is not a known provider's. */
export async function authorizeUrl(provider: Provider, pending: PendingSignIn, page?: { host: string; hostname: string }): Promise<string> {
  const url = new URL(provider.authorize);
  // Also a sign-in page on this page's own host when that host is the relay itself (a test or demo relay such as the
  // Companion test server, never portal.<domain>): it already serves this page, so it only skips a real provider.
  const ownRelay = !!page && !page.hostname.startsWith("portal.") && url.host === page.host;
  if (url.protocol !== "https:" || (!PROVIDER_HOSTS.has(url.hostname) && !ownRelay)) throw new Error(`Unexpected sign-in address for ${provider.name}.`);
  url.searchParams.set("state", pending.state);
  // What comes back, and where, is never up to the address Cuebot sent: a code in the query or an ID token in the
  // fragment (the default for each), with a nonce only this device made.
  url.searchParams.delete("response_mode");
  url.searchParams.delete("nonce");
  url.searchParams.set("response_type", pending.nonce ? "id_token" : "code");
  if (pending.nonce) {
    url.searchParams.set("nonce", await signInNonce(pending));
  } else if (provider.pkce) {
    url.searchParams.set("code_challenge", await challenge(pending.verifier));
    url.searchParams.set("code_challenge_method", "S256");
  }
  return url.toString();
}

/**
 * The provider's answer on /auth/return, checked against what this tab sent. A code is only taken from the query and an
 * ID token only from the fragment; errors come in either (Twitch puts them in the query).
 */
export function readReturn(search: string, hash: string, pending: PendingSignIn | null): { code: string } | { idToken: string } | { error: string } {
  const query = new URLSearchParams(search);
  const fragment = new URLSearchParams(hash.replace(/^#/, ""));
  if (!pending) return { error: "This sign-in was started in another tab or has expired. Open the invite link again." };
  const mine = [fragment, query].filter((p) => p.get("state") === pending.state);
  if (mine.length === 0) return { error: "This sign-in did not come from this page. Start again." };
  const error = mine.map((p) => p.get("error")).find((e) => e);
  if (error) return { error: error === "access_denied" ? "The sign-in was cancelled." : `The sign-in failed (${error}).` };
  if (pending.nonce) {
    const idToken = mine.includes(fragment) ? fragment.get("id_token") : null;
    return idToken ? { idToken } : { error: "The provider did not send a sign-in token. Start again." };
  }
  const code = mine.includes(query) ? query.get("code") : null;
  return code ? { code } : { error: "The provider did not send a sign-in code. Start again." };
}

/**
 * The Cuebot phone app signs in through this same return page (providers allow one return address), with a state that
 * starts with this. "." never appears in base64url, so a browser sign-in's state never does.
 */
export const APP_STATE = "app.";

const APP_PACKAGE = "digital.techdaddy.cuebot.companion";

/** Whether the provider's answer belongs to a sign-in the phone app started. */
export function isAppReturn(search: string, hash: string): boolean {
  return isAppAnswer(new URLSearchParams(hash.replace(/^#/, ""))) || isAppAnswer(new URLSearchParams(search));
}

function isAppAnswer(p: URLSearchParams): boolean {
  return p.get("state")?.startsWith(APP_STATE) ?? false;
}

/**
 * The link that hands the provider's answer to the phone app: cuebot-portal://signin?code=…&state=… (or
 * id_token=…). On Android an intent: link names the app's package, so only the Cuebot app can receive it (the app also
 * checks the state, and a code or token is useless without the verifier the app kept).
 */
export function appReturnLink(search: string, hash: string, userAgent: string): string {
  const fragment = new URLSearchParams(hash.replace(/^#/, ""));
  const inFragment = isAppAnswer(fragment);
  const p = inFragment ? fragment : new URLSearchParams(search);
  const out = new URLSearchParams();
  for (const k of [inFragment ? "id_token" : "code", "state", "error"]) {
    const v = p.get(k);
    if (v !== null) out.set(k, v);
  }
  return /Android/.test(userAgent)
    ? `intent://signin?${out}#Intent;scheme=cuebot-portal;package=${APP_PACKAGE};end`
    : `cuebot-portal://signin?${out}`;
}

/** relay.<domain> next to portal.<domain>; the same host anywhere else (workers.dev, wrangler dev). */
export function relayOrigin(location: { protocol: string; host: string; hostname: string }): string {
  if (location.hostname.startsWith("portal.")) return `wss://relay.${location.host.slice("portal.".length)}`;
  return `${location.protocol === "https:" ? "wss" : "ws"}://${location.host}`;
}

/** A short name for this device in the streamer's list, from the browser's own description. */
export function deviceName(userAgent: string): string {
  const browser = /Edg\//.test(userAgent) ? "Edge" : /OPR\//.test(userAgent) ? "Opera" : /Firefox\//.test(userAgent) ? "Firefox"
    : /Chrome\//.test(userAgent) ? "Chrome" : /Safari\//.test(userAgent) ? "Safari" : "Browser";
  const os = /iPhone|iPad/.test(userAgent) ? "iOS" : /Android/.test(userAgent) ? "Android" : /Windows/.test(userAgent) ? "Windows"
    : /Mac OS X/.test(userAgent) ? "macOS" : /Linux/.test(userAgent) ? "Linux" : "";
  return os ? `${browser} on ${os}` : browser;
}

/** Words for the relay's close codes (services/portal/RELAY.md). */
export function closeReason(code: number): string {
  switch (code) {
    case 4404:
    case 4503:
      return "The streamer's Cuebot is not online right now. Try again when it is running.";
    case 4403:
      return "The streamer has closed the mod portal.";
    case 4429:
      return "Too many people are connecting right now. Try again in a minute.";
    default:
      return "The connection to the streamer's Cuebot was lost.";
  }
}
