package digital.techdaddy.cuebot.companion

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import digital.techdaddy.cuebot.companion.data.KeyValueStore
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.longOrNull

/** Something waiting for a yes: a mod's change, or Cuebot's own request (e.g. "Switch the category to Helldivers 2?"). */
data class Alert(val key: String, val title: String, val text: String) {
    /** Where a tap leads: a streamer's request is answered in their open portal, everything else in "Waiting for your OK". */
    val opens: String get() = if (key.startsWith("mod-request-")) "mods" else APPROVALS

    companion object { const val APPROVALS = "approvals" }
}

/**
 * Shows [Alert]s as notifications, so a request is seen even while the deck fills the screen. Tapping one opens the
 * Mods tab. The app checks for requests only while it runs (no background networking), so these come while it is
 * open or was just put aside. Without the notification permission (Android 13+), nothing is shown.
 */
class AndroidAlerts(private val context: Context) {
    init {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(CHANNEL, "Requests and approvals", NotificationManager.IMPORTANCE_HIGH).apply {
                description = "Cuebot asks for a yes: a mod's change, or switching the category to the game you play."
            }
            context.getSystemService(NotificationManager::class.java)?.createNotificationChannel(channel)
        }
    }

    fun show(alert: Alert) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) return
        val open = Intent(context, MainActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP)
            .putExtra("tab", "mods").putExtra("open", alert.opens)
        val tap = PendingIntent.getActivity(context, alert.key.hashCode(), open, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val notification = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(alert.title)
            .setContentText(alert.text)
            .setStyle(NotificationCompat.BigTextStyle().bigText(alert.text))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setContentIntent(tap)
            .setAutoCancel(true)
            .build()
        try {
            NotificationManagerCompat.from(context).notify(alert.key.hashCode(), notification)
        } catch (_: SecurityException) {
            // The permission was taken back between the check and now.
        }
    }

    private companion object {
        const val CHANNEL = "requests"
    }
}

/**
 * Remembers which ids were already announced, so each request alerts once. With a [store] the memory is kept under
 * [key] in the app's settings, so restarting the app does not announce the same requests again. Ids that are gone
 * (answered elsewhere or expired) are forgotten, and any id after [KEEP_FOR_MS] even if still listed.
 */
class AlertMemory(
    private val store: KeyValueStore? = null,
    private val key: String = "",
    private val now: () -> Long = System::currentTimeMillis,
    private val alert: (Alert) -> Unit,
) {
    /** Each id and when it was first seen (Unix milliseconds). */
    private val seen: MutableMap<String, Long> = load()

    /** Alerts for the items not seen before; forgets ids that are gone (answered elsewhere or expired). */
    @Synchronized
    fun <T> update(items: List<T>, id: (T) -> String, toAlert: (T) -> Alert) {
        val ids = items.map(id).toSet()
        val time = now()
        val before = seen.toMap()
        seen.entries.removeAll { (k, at) -> k !in ids || time - at >= KEEP_FOR_MS }
        val fresh = items.filter { item -> id(item).let { it.isNotEmpty() && seen.putIfAbsent(it, time) == null } }
        if (seen != before) save()
        fresh.forEach { alert(toAlert(it)) }
    }

    private fun load(): MutableMap<String, Long> {
        val text = store?.get(key) ?: return mutableMapOf()
        val obj = runCatching { Json.parseToJsonElement(text).jsonObject }.getOrNull() ?: return mutableMapOf()
        return obj.mapNotNull { (k, v) -> (v as? JsonPrimitive)?.longOrNull?.let { k to it } }.toMap(mutableMapOf())
    }

    private fun save() {
        store?.put(key, JsonObject(seen.mapValues { JsonPrimitive(it.value) }).toString())
    }

    companion object {
        /** Cuebot drops unanswered changes after 7 days. */
        const val KEEP_FOR_MS = 8L * 24 * 60 * 60 * 1000
    }
}
