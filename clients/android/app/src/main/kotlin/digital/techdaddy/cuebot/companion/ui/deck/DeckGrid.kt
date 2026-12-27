package digital.techdaddy.cuebot.companion.ui.deck

import androidx.compose.ui.graphics.lerp
import digital.techdaddy.cuebot.companion.ui.margin
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.Constraints
import androidx.compose.runtime.setValue
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.animation.Animatable
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathFillType
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Fill
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import digital.techdaddy.cuebot.companion.AppContainer
import digital.techdaddy.cuebot.companion.data.RemoteImages
import digital.techdaddy.cuebot.companion.ui.theme.LocalCuebotColors
import digital.techdaddy.cuebot.companion.ui.theme.cuebotColor
import digital.techdaddy.cuebot.core.DeckItem
import digital.techdaddy.cuebot.core.DeckView
import digital.techdaddy.cuebot.core.SvgIcon
import kotlinx.coroutines.launch
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/** Where the cells go: pure geometry, so it can be checked at any screen size. Sizes are in dp. */
data class DeckLayout(val cellWidth: Float, val cellHeight: Float, val originX: Float, val originY: Float, val gap: Float) {
    fun x(column: Int) = originX + column * (cellWidth + gap)
    fun y(row: Int) = originY + row * (cellHeight + gap)

    companion object {
        /** `columns × rows` cells with [gap], as large as fit and a little wider than tall at most, centred. */
        fun of(width: Float, height: Float, rows: Int, columns: Int, gap: Float, padding: Float): DeckLayout {
            val r = max(1, rows).toFloat()
            val c = max(1, columns).toFloat()
            val w = max(0f, (width - 2 * padding - gap * (c - 1)) / c)
            val h = max(0f, (height - 2 * padding - gap * (r - 1)) / r)
            val side = min(w, h * 1.6f)
            val cellHeight = min(h, w * 1.6f)
            val usedWidth = side * c + gap * (c - 1)
            val usedHeight = cellHeight * r + gap * (r - 1)
            return DeckLayout(side, cellHeight, (width - usedWidth) / 2, (height - usedHeight) / 2, gap)
        }
    }
}

private fun contrast(a: Float, b: Float) = (maxOf(a, b) + 0.05f) / (minOf(a, b) + 0.05f)

/** Black or white, whichever is further from the title's own colour. */
private fun behindTitle(title: Color) = if (title.luminance() > 0.18f) Color.Black else Color.White

/**
 * How strong the patch behind a key's title is. None where the deck's own colours read well (3:1). Otherwise as faint as
 * still gives 4.5:1. Over a picture, whose colours are unknown, at least 0.55.
 */
internal fun titleBacking(title: Color, background: Color, picture: Boolean): Float {
    if (!picture && contrast(title.luminance(), background.luminance()) >= 3f) return 0f
    val least = if (picture) 0.55f else 0.35f
    val behind = behindTitle(title)
    return generateSequence(least) { it + 0.05f }.takeWhile { it < 1f }
        .firstOrNull { contrast(title.luminance(), lerp(background, behind, it).luminance()) >= 4.5f } ?: 0.95f
}

/** The deck's grid: `columns × rows` cells with the deck's gap. Empty cells are left blank. */
@Composable
fun DeckGrid(vm: DeckViewModel, container: AppContainer, view: DeckView, streamMode: Boolean, modifier: Modifier = Modifier) {
    BoxWithConstraints(modifier) {
        val layout = DeckLayout.of(maxWidth.value, maxHeight.value, view.rows, view.columns, view.gap.toFloat(), if (streamMode) 8f else margin(maxWidth).value)
        view.items.filter { it.row < view.rows && it.column < view.columns }.forEach { item ->
            DeckButton(
                vm, container, item, layout.cellWidth.dp, layout.cellHeight.dp,
                Modifier.offset(layout.x(item.column).dp, layout.y(item.row).dp),
            )
        }
    }
}

@Composable
private fun DeckButton(vm: DeckViewModel, container: AppContainer, item: DeckItem, width: Dp, height: Dp, modifier: Modifier) {
    val colors = LocalCuebotColors.current
    val haptics = LocalHapticFeedback.current
    val scope = rememberCoroutineScope()
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val scale by animateFloatAsState(if (pressed) 0.92f else 1f, tween(120), label = "press")
    val flash = remember { Animatable(Color.Transparent) }
    val side = min(width.value, height.value)
    val shape = RoundedCornerShape((side * 0.14f).dp)
    val titleColor = cuebotColor(item.titleColor, colors.text)
    val base = container.connection.endpoint?.httpBase
    val measurer = rememberTextMeasurer()
    val density = LocalDensity.current
    val background = cuebotColor(item.background, colors.raised)
    // The deck's own colours stay as they were made. A title that is hard to read on them gets a soft patch behind it.
    val behind = behindTitle(titleColor)
    val backing = titleBacking(titleColor, background, item.backgroundImage.isNotEmpty())
    val iconUrl = RemoteImages.url(item.iconUrl, base)
    val iconSize = side * when {
        iconUrl != null -> 0.38f
        item.icon.isEmpty() -> 0f
        item.title.isEmpty() -> 0.5f
        else -> 0.34f
    }
    val baseStyle = LocalTextStyle.current
    val (font, showIcon) = remember(item.title, width, height, iconSize, backing, measurer, density, baseStyle) {
        with(density) {
            val room = Constraints(maxWidth = (width - if (backing == 0f) 12.dp else 20.dp).roundToPx().coerceAtLeast(1))
            // With large system text a small button's title may go below 10sp, but never smaller than it looks at normal size.
            val least = (10 / fontScale.coerceAtLeast(1f)).roundToInt()
            val largest = max(10, (side * 0.15f).toInt())
            fun fits(size: Int, icon: Float): Boolean {
                val style = baseStyle.copy(fontSize = size.sp, lineHeight = (size * 1.15f).sp, fontWeight = FontWeight.SemiBold)
                val result = measurer.measure(item.title, style, constraints = room)
                return result.size.height <= (height - (16 + icon).dp).roundToPx() &&
                    item.title.split(' ').all { measurer.measure(it, style).size.width <= room.maxWidth }
            }
            // The icon goes before the letters get smaller than 10sp.
            val withIcon = (largest downTo 10).firstOrNull { fits(it, iconSize) }
            val size = withIcon ?: (largest downTo least).firstOrNull { fits(it, 0f) } ?: least
            size to (withIcon != null || item.title.isEmpty())
        }
    }
    var spoken by remember(item.id) { mutableStateOf("") }

    Box(
        modifier
            .size(width, height)
            .scale(scale)
            .clip(shape)
            .background(cuebotColor(item.background, colors.raised))
            .clickable(interactionSource = interaction, indication = null) {
                scope.launch {
                    val result = vm.press(item)
                    spoken = if (result == DeckViewModel.PressResult.Ok) "Pressed ${item.accessibilityName}" else "Couldn’t confirm ${item.accessibilityName}. Check before trying again."
                    haptics.performHapticFeedback(if (result == DeckViewModel.PressResult.Ok) HapticFeedbackType.Confirm else HapticFeedbackType.Reject)
                    if (result == DeckViewModel.PressResult.Failed) {
                        flash.animateTo(colors.bad.copy(alpha = 0.55f), tween(150))
                        flash.animateTo(Color.Transparent, tween(500, delayMillis = 300))
                    }
                }
            }
            .semantics(mergeDescendants = true) {
                contentDescription = item.accessibilityName
                liveRegion = LiveRegionMode.Polite
                stateDescription = listOf(item.value, spoken).filter { it.isNotBlank() }.joinToString(", ")
            }
            .testTag("deck-button-${item.id}"),
    ) {
        RemoteImages.url(item.backgroundImage, base)?.let { RemoteImage(container, it, ContentScale.Crop, Modifier.fillMaxSize()) }
        Column(Modifier.fillMaxSize().padding(6.dp), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = androidx.compose.foundation.layout.Arrangement.Center) {
            if (showIcon && iconUrl != null) {
                RemoteImage(container, iconUrl, ContentScale.Fit, Modifier.size((side * 0.38f).dp))
            } else if (showIcon && item.icon.isNotEmpty()) {
                DeckIcon(container, item.icon, cuebotColor(item.iconColor, titleColor), (side * if (item.title.isEmpty()) 0.5f else 0.34f).dp)
            }
            if (item.title.isNotEmpty()) {
                Spacer(Modifier.height(4.dp))
                Text(
                    item.title,
                    color = titleColor,
                    modifier = if (backing == 0f) Modifier
                        else Modifier.background(behind.copy(alpha = backing), RoundedCornerShape(6.dp)).padding(horizontal = 4.dp),
                    fontSize = font.sp,
                    lineHeight = (font * 1.15f).sp,
                    fontWeight = FontWeight.SemiBold,
                    textAlign = TextAlign.Center,
                    overflow = TextOverflow.Ellipsis,
                )
            }
        }
        if (item.value.isNotEmpty()) {
            Text(
                item.value,
                color = Color.White,
                fontSize = max(10f, side * 0.12f).sp,
                fontWeight = FontWeight.Bold,
                maxLines = 1,
                modifier = Modifier.align(Alignment.TopEnd).padding(5.dp).clip(CircleShape).background(Color.Black.copy(alpha = 0.45f))
                    .padding(horizontal = 5.dp, vertical = 1.dp),
            )
        }
        Box(Modifier.fillMaxSize().background(flash.value))
    }
}

/** An Iconify icon drawn in one colour, once it has loaded (nothing until then, or when it cannot be drawn). */
@Composable
private fun DeckIcon(container: AppContainer, name: String, color: Color, size: Dp) {
    val icon by produceState(container.icons.cached(name), name) { value = container.icons.icon(name) }
    icon?.let { SvgIconView(it, color, Modifier.size(size)) }
}

@Composable
fun SvgIconView(icon: SvgIcon, color: Color, modifier: Modifier) {
    Canvas(modifier) {
        val scale = min(size.width / icon.width.toFloat(), size.height / icon.height.toFloat())
        val dx = (size.width - icon.width.toFloat() * scale) / 2 - icon.minX.toFloat() * scale
        val dy = (size.height - icon.height.toFloat() * scale) / 2 - icon.minY.toFloat() * scale
        fun p(point: SvgIcon.Point) = Offset(point.x.toFloat() * scale + dx, point.y.toFloat() * scale + dy)
        for (shape in icon.shapes) {
            val path = Path()
            for (segment in shape.segments) {
                when (segment) {
                    is SvgIcon.Segment.Move -> p(segment.p).let { path.moveTo(it.x, it.y) }
                    is SvgIcon.Segment.Line -> p(segment.p).let { path.lineTo(it.x, it.y) }
                    is SvgIcon.Segment.Cubic -> { val a = p(segment.c1); val b = p(segment.c2); val c = p(segment.p); path.cubicTo(a.x, a.y, b.x, b.y, c.x, c.y) }
                    is SvgIcon.Segment.Quad -> { val a = p(segment.c); val b = p(segment.p); path.quadraticTo(a.x, a.y, b.x, b.y) }
                    SvgIcon.Segment.Close -> path.close()
                }
            }
            if (shape.fill) {
                path.fillType = if (shape.evenOdd) PathFillType.EvenOdd else PathFillType.NonZero
                drawPath(path, color, style = Fill)
            }
            shape.strokeWidth?.let { w ->
                drawPath(path, color, style = Stroke(
                    width = (w * scale).toFloat(),
                    cap = if (shape.roundCaps) StrokeCap.Round else StrokeCap.Butt,
                    join = if (shape.roundJoins) StrokeJoin.Round else StrokeJoin.Miter,
                ))
            }
        }
    }
}

@Composable
private fun RemoteImage(container: AppContainer, url: String, scale: ContentScale, modifier: Modifier) {
    val bitmap by produceState(container.images.cached(url), url) { value = container.images.load(url) }
    bitmap?.let { Image(it.asImageBitmap(), contentDescription = null, contentScale = scale, modifier = modifier) }
}
