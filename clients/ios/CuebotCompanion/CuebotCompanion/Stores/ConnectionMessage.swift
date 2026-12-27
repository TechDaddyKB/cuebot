import CuebotKit

enum ConnectionMessage {
    static func describe(_ error: CuebotError) -> String {
        switch error {
        case .unreachable(let message): message
        case .unauthorized: "Cuebot did not accept the token. Pair again."
        case .notFound: "Cuebot does not know that (it may need an update)."
        case .tooManyStreams: "Too many live connections are open to Cuebot."
        case .http(503, _): "Cuebot is busy. Try again in a moment."
        case .http(let status, _): "Cuebot answered \(status)."
        case .invalidResponse(let message): "Cuebot's answer was not understood (\(message))."
        }
    }
}
