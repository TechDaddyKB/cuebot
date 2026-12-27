package digital.techdaddy.cuebot.companion.ui.settings

import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.getValue
import android.content.Context
import android.net.Uri
import androidx.annotation.OptIn
import androidx.camera.core.CameraSelector
import androidx.camera.core.ExperimentalGetImage
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.google.mlkit.vision.barcode.BarcodeScanner
import com.google.mlkit.vision.barcode.BarcodeScannerOptions
import com.google.mlkit.vision.barcode.BarcodeScanning
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.common.InputImage
import kotlinx.coroutines.suspendCancellableCoroutine
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.coroutines.resume

private fun qrScanner(): BarcodeScanner =
    BarcodeScanning.getClient(BarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build())

/** The code to report from a camera picture: one that is [wanted] if there is any, so an unrelated code beside it never hides it. */
internal fun pickCode(codes: List<String>, wanted: (String) -> Boolean): String? = codes.firstOrNull(wanted) ?: codes.firstOrNull()

/** Reports a code once while it stays in view, and again when it comes back after [AGAIN_MS] (to retry after an error). */
internal class CodeGate(private val now: () -> Long = System::currentTimeMillis) {
    private var last: String? = null
    private var seen = 0L

    fun isNew(code: String): Boolean {
        val time = now()
        val fresh = code != last || time - seen >= AGAIN_MS
        last = code
        seen = time
        return fresh
    }

    companion object { const val AGAIN_MS = 2_000L }
}

/** The camera, reporting the QR codes it sees, [wanted] ones first (ML Kit's bundled model: works offline). */
@Composable
fun QrScanner(onCode: (String) -> Unit, wanted: (String) -> Boolean, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    val lifecycle = LocalLifecycleOwner.current
    val report by rememberUpdatedState(onCode)
    val previewView = remember { PreviewView(context).apply { scaleType = PreviewView.ScaleType.FILL_CENTER } }
    DisposableEffect(lifecycle) {
        val scanner = qrScanner()
        val executor = Executors.newSingleThreadExecutor()
        val gate = CodeGate()
        val disposed = AtomicBoolean(false)
        val providerFuture = ProcessCameraProvider.getInstance(context)
        var provider: ProcessCameraProvider? = null
        providerFuture.addListener({
            if (disposed.get()) return@addListener
            val p = providerFuture.get().also { provider = it }
            val preview = Preview.Builder().build().also { it.surfaceProvider = previewView.surfaceProvider }
            val analysis = ImageAnalysis.Builder().setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST).build()
            analysis.setAnalyzer(executor, Analyzer(scanner, wanted) { code ->
                ContextCompat.getMainExecutor(context).execute {
                    if (!disposed.get() && gate.isNew(code)) report(code)
                }
            })
            runCatching {
                p.unbindAll()
                p.bindToLifecycle(lifecycle, CameraSelector.DEFAULT_BACK_CAMERA, preview, analysis)
            }.recoverCatching {
                p.bindToLifecycle(lifecycle, CameraSelector.DEFAULT_FRONT_CAMERA, preview, analysis)
            }
        }, ContextCompat.getMainExecutor(context))
        onDispose {
            disposed.set(true)
            provider?.unbindAll()
            scanner.close()
            executor.shutdown()
        }
    }
    AndroidView({ previewView }, modifier)
}

private class Analyzer(private val scanner: BarcodeScanner, private val wanted: (String) -> Boolean, private val found: (String) -> Unit) : ImageAnalysis.Analyzer {
    @OptIn(ExperimentalGetImage::class)
    override fun analyze(proxy: androidx.camera.core.ImageProxy) {
        val image = proxy.image ?: return proxy.close()
        scanner.process(InputImage.fromMediaImage(image, proxy.imageInfo.rotationDegrees))
            .addOnSuccessListener { codes ->
                pickCode(codes.mapNotNull { it.rawValue }, wanted)?.let(found)
            }
            .addOnCompleteListener { proxy.close() }
    }
}

/** QR codes in a picked image (a photo or screenshot of Cuebot's pairing code). Null when it cannot be read. */
object QrImageReader {
    suspend fun codes(context: Context, uri: Uri): List<String>? {
        val image = runCatching { InputImage.fromFilePath(context, uri) }.getOrNull() ?: return null
        val scanner = qrScanner()
        return try {
            suspendCancellableCoroutine { cont ->
                scanner.process(image)
                    .addOnSuccessListener { codes -> cont.resume(codes.mapNotNull { it.rawValue }) }
                    .addOnFailureListener { cont.resume(null) }
            }
        } finally {
            scanner.close()
        }
    }
}
