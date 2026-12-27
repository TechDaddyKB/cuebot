import CuebotKit
import Foundation
import Observation
import UserNotifications

/// Shows requests waiting for a yes (a mod's change for the streamer, or Cuebot's own request for a mod) as local
/// notifications, so they are seen from any page. Like the Android app's Alerts.kt. The app checks only while it is in
/// front (no background networking), so these come while it is open; they show as banners there too. iOS asks for
/// permission the first time there is something to show. Tapping one opens the Mods page.
///
/// Local notifications need no entitlement or Info.plist key (only push notifications do).
@MainActor @Observable
final class RequestAlerts {
    /// Goes up each time a notification is tapped: the root view then opens the Mods page.
    private(set) var openApprovals = false
    private(set) var openModsCount = 0

    private let defaults: UserDefaults
    private let enabled: Bool
    private var memories: [String: AlertMemory] = [:]
    private var delegate: NotificationDelegate?

    init(defaults: UserDefaults = .standard, enabled: Bool = !UITestSupport.notificationsOff) {
        self.defaults = defaults
        self.enabled = enabled
        guard enabled else { return }
        let delegate = NotificationDelegate { [weak self] key in
            self?.openApprovals = key.hasPrefix("request-") || key.hasPrefix("change-")
            self?.openModsCount += 1
        }
        self.delegate = delegate
        UNUserNotificationCenter.current().delegate = delegate   // the center keeps it weakly
    }

    /// Alerts the items not announced before. `memory` names the list ("approvals", "mod-requests"); what was announced
    /// is kept on this phone, so a restart does not announce the same requests again.
    func announce<T>(_ items: [T], memory name: String, id: (T) -> String, alert: (T) -> RequestAlert) {
        let key = "alerts.seen.\(name)"
        var memory = memories[name] ?? defaults.data(forKey: key).flatMap { try? JSONDecoder().decode(AlertMemory.self, from: $0) } ?? AlertMemory()
        let fresh = memory.fresh(items, id: id)
        if memory != memories[name] {
            memories[name] = memory
            defaults.set(try? JSONEncoder().encode(memory), forKey: key)
        }
        guard enabled else { return }
        for item in fresh {
            let a = alert(item)
            Task { await Self.post(key: a.key, title: a.title, text: a.text) }
        }
    }

    /// Asks for permission the first time; without it nothing is shown.
    nonisolated private static func post(key: String, title: String, text: String) async {
        let center = UNUserNotificationCenter.current()
        var status = await center.notificationSettings().authorizationStatus
        if status == .notDetermined {
            status = (try? await center.requestAuthorization(options: [.alert, .sound])) == true ? .authorized : .denied
        }
        guard status == .authorized || status == .provisional || status == .ephemeral else { return }
        let content = UNMutableNotificationContent()
        content.title = title
        content.body = text
        content.sound = .default
        try? await center.add(UNNotificationRequest(identifier: key, content: content, trigger: nil))
    }
}

/// Shows the notifications while the app is in front too, and reports taps. Not tied to the main actor: iOS calls it
/// from its own queue.
private final class NotificationDelegate: NSObject, UNUserNotificationCenterDelegate, Sendable {
    private let onTap: @MainActor @Sendable (String) -> Void

    init(onTap: @escaping @MainActor @Sendable (String) -> Void) {
        self.onTap = onTap
    }

    // Unnamed parameters: every notification shows the same way, and a tap always opens Mods.
    func userNotificationCenter(_: UNUserNotificationCenter, willPresent _: UNNotification) async -> UNNotificationPresentationOptions {
        [.banner, .list, .sound]
    }

    func userNotificationCenter(_: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        await onTap(response.notification.request.identifier)
    }
}
