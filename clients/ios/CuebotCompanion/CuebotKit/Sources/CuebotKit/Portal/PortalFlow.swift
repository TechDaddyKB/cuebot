import Foundation

/// What an invite link (or a saved membership) points at: the streamer's relay ID, the fingerprint of their Cuebot's
/// identity key, the invite secret when joining, and where the relay is. Everything comes from the link's fragment,
/// which no server sees (docs/design/MOD_PORTAL_PLAN.md, section 4).
public struct PortalTarget: Codable, Hashable, Sendable {
    public var relay: String
    public var fingerprint: String
    public var relayOrigin: String
    public var invite: String?

    public init(relay: String, fingerprint: String, relayOrigin: String, invite: String? = nil) {
        self.relay = relay
        self.fingerprint = fingerprint
        self.relayOrigin = relayOrigin
        self.invite = invite
    }

    /// Reads `https://portal.<domain>/#i=<invite>&r=<relay id>&k=<fingerprint>`; nil when it is not an invite (or
    /// portal) link. The relay is relay.<domain> next to portal.<domain>, else the link's own host.
    public static func parse(_ link: String) -> PortalTarget? {
        guard let url = URLComponents(string: link.trimmingCharacters(in: .whitespacesAndNewlines)),
              url.scheme == "https", let host = url.host, !host.isEmpty, let fragment = url.fragment else { return nil }
        var p: [String: String] = [:]
        for part in fragment.split(separator: "&") {
            guard let at = part.firstIndex(of: "="), at != part.startIndex else { continue }
            p[String(part[..<at])] = String(part[part.index(after: at)...]).removingPercentEncoding
        }
        let relay = p["r"] ?? "", fingerprint = p["k"] ?? "", invite = p["i"].flatMap { $0.isEmpty ? nil : $0 }
        guard relay.wholeMatch(of: /[a-z2-7]{32}/) != nil, fingerprint.wholeMatch(of: /[A-Za-z0-9_-]{43}/) != nil else { return nil }
        if let invite, invite.wholeMatch(of: /[A-Za-z0-9_-]{43}/) == nil { return nil }
        let full = url.port.map { "\(host):\($0)" } ?? host
        let origin = full.hasPrefix("portal.") ? "wss://relay.\(full.dropFirst("portal.".count))" : "wss://\(full)"
        return PortalTarget(relay: relay, fingerprint: fingerprint, relayOrigin: origin, invite: invite)
    }
}

/// A provider as Cuebot describes it (`providers`): the authorize URL lacks only state and the PKCE challenge or nonce.
public struct PortalProvider: Hashable, Sendable, Identifiable {
    public var id: String, name: String, authorize: String, pkce: Bool
    /// Cuebot's one-time value when this provider signs in with an ID token (older Cuebots never do), else nil.
    public var nonce: String?

    public init(id: String, name: String, authorize: String, pkce: Bool, nonce: String? = nil) {
        self.id = id
        self.name = name
        self.authorize = authorize
        self.pkce = pkce
        self.nonce = nonce
    }

    public static func list(_ answer: PortalAnswer) -> [PortalProvider] {
        guard case .array(let items)? = answer["providers"] else { return [] }
        return items.compactMap { item in
            guard let id = item["id"]?.string, let authorize = item["authorize"]?.string else { return nil }
            var pkce = false
            if case .bool(let b)? = item["pkce"] { pkce = b }
            let nonce = item["flow"]?.string == "id_token" ? item["nonce"]?.string.flatMap { $0.isEmpty ? nil : $0 } : nil
            return PortalProvider(id: id, name: item["name"]?.string ?? id, authorize: authorize, pkce: pkce, nonce: nonce)
        }
    }
}

/// What survives the trip to the provider and back.
public struct PendingSignIn: Codable, Hashable, Sendable {
    public var target: PortalTarget, provider: String, state: String, verifier: String
    /// Set for an ID-token sign-in: Cuebot's one-time value. Without it the provider answers with a code.
    public var nonce: String? = nil
}

/// The sign-in steps that need no screen or network (services/portal/web/flow.ts does the same in a browser). The provider
/// sends the mod back to the one fixed return page on portal.<domain>; when the state starts with `appState`, that page
/// hands the code or token to this app (cuebot-portal://signin?code=…&state=… or id_token=…) instead of signing the browser in.
public enum PortalSignIn {
    /// The prefix the return page looks for; "." never appears in base64url, so a browser's own state never has it.
    public static let appState = "app."
    public static let returnScheme = "cuebot-portal"
    public static let returnHost = "signin"

    /// What this app tells Cuebot it can do (`providers`).
    public static let flows: PortalAnswer = ["flows": .array([.string("id_token")])]

    /// Only the provider pages Cuebot may send a mod to.
    private static let providerHosts: Set<String> = ["accounts.google.com", "id.twitch.tv", "discord.com"]

    public static func start(_ target: PortalTarget, _ provider: PortalProvider) -> PendingSignIn {
        PendingSignIn(target: target, provider: provider.id, state: appState + PortalCrypto.base64Url(PortalCrypto.randomBytes(32)),
                      verifier: PortalCrypto.base64Url(PortalCrypto.randomBytes(48)), nonce: provider.nonce)
    }

    public static func challenge(_ verifier: String) -> String { PortalCrypto.base64Url(PortalCrypto.sha256(Data(verifier.utf8))) }

    /// The nonce the provider puts in the ID token: Cuebot's one-time value tied to the Cuebot this phone pinned, the
    /// provider, the invite and the verifier only this app knows (PortalNonces.Bind in Cuebot).
    public static func signInNonce(_ p: PendingSignIn) -> String {
        let parts: [String] = ["cuebot-portal-signin-v1", p.target.fingerprint, p.provider, p.nonce ?? "", p.verifier, p.target.invite ?? ""]
        return PortalCrypto.base64Url(PortalCrypto.sha256(Data(parts.joined(separator: "\n").utf8)))
    }

    public struct NotAllowed: Error, Sendable { public let message: String }

    /// A sign-in page on the invite's own host, when that host is the relay itself (a test or demo relay such as the
    /// Companion test server, never relay.<domain> behind portal.<domain>). The mod already trusts that host with the
    /// whole link; this only lets it skip a real provider.
    static func onOwnRelay(_ url: URLComponents, _ target: PortalTarget) -> Bool {
        guard target.relayOrigin.hasPrefix("wss://") else { return false }
        let own = String(target.relayOrigin.dropFirst("wss://".count))
        guard !own.hasPrefix("relay."), let host = url.host else { return false }
        let full = url.port.map { $0 == 443 ? host : "\(host):\($0)" } ?? host
        return full == own
    }

    /// The address to send the mod to; throws when Cuebot named a page that is not a known provider's.
    public static func authorizeURL(_ provider: PortalProvider, _ pending: PendingSignIn) throws(NotAllowed) -> URL {
        guard var url = URLComponents(string: provider.authorize), url.scheme == "https", let host = url.host,
              providerHosts.contains(host) || onOwnRelay(url, pending.target)
        else { throw NotAllowed(message: "Unexpected sign-in address for \(provider.name).") }
        // What comes back, and where, is never up to the address Cuebot sent: a code in the query or an ID token in the
        // fragment (the default for each), with a nonce only this phone made.
        let ours: Set<String> = ["state", "code_challenge", "code_challenge_method", "response_type", "response_mode", "nonce"]
        var items = (url.queryItems ?? []).filter { !ours.contains($0.name) }
        items.append(URLQueryItem(name: "state", value: pending.state))
        items.append(URLQueryItem(name: "response_type", value: pending.nonce != nil ? "id_token" : "code"))
        if pending.nonce != nil {
            items.append(URLQueryItem(name: "nonce", value: signInNonce(pending)))
        } else if provider.pkce {
            items.append(URLQueryItem(name: "code_challenge", value: challenge(pending.verifier)))
            items.append(URLQueryItem(name: "code_challenge_method", value: "S256"))
        }
        url.queryItems = items
        guard let result = url.url else { throw NotAllowed(message: "Unexpected sign-in address for \(provider.name).") }
        return result
    }

    public enum Return: Equatable, Sendable {
        case code(String)
        case idToken(String)
        case failed(String)
    }

    /// The return page's hand-over (`cuebot-portal://signin?…`), checked against the sign-in this app started.
    public static func readReturn(_ link: URL, pending: PendingSignIn?) -> Return {
        guard let url = URLComponents(url: link, resolvingAgainstBaseURL: false), url.scheme == returnScheme, url.host == returnHost else {
            return .failed("That is not a sign-in answer.")
        }
        var p: [String: String] = [:]
        for item in url.queryItems ?? [] { if let v = item.value { p[item.name] = v } }
        guard let pending else { return .failed("This sign-in has expired. Open the invite again.") }
        guard p["state"] == pending.state else { return .failed("This sign-in did not come from this app. Start again.") }
        if let error = p["error"] { return .failed(error == "access_denied" ? "The sign-in was cancelled." : "The sign-in failed (\(error)).") }
        if pending.nonce != nil {
            guard let token = p["id_token"], !token.isEmpty else { return .failed("The provider did not send a sign-in token. Start again.") }
            return .idToken(token)
        }
        guard let code = p["code"], !code.isEmpty else { return .failed("The provider did not send a sign-in code. Start again.") }
        return .code(code)
    }
}

/// One answer from the streamer's Cuebot over the link: every answer has "ok".
public typealias PortalAnswer = [String: JSONValue]

public extension Dictionary where Key == String, Value == JSONValue {
    var ok: Bool { if case .bool(true)? = self["ok"] { return true } else { return false } }
    var error: String? { if case .string(let s)? = self["error"] { return s } else { return nil } }
    func text(_ name: String) -> String? { if case .string(let s)? = self[name] { return s } else { return nil } }
}
