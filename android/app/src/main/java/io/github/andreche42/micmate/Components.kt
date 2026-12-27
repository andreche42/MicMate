package io.github.andreche42.micmate

import android.os.Build
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.contentColorFor
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin
import kotlin.math.sqrt

@Composable
fun MicMateTheme(content: @Composable () -> Unit) {
    val dark = isSystemInDarkTheme()
    val context = LocalContext.current
    MaterialTheme(
        colorScheme = when {
            Build.VERSION.SDK_INT >= 31 && dark -> dynamicDarkColorScheme(context)
            Build.VERSION.SDK_INT >= 31 -> dynamicLightColorScheme(context)
            dark -> darkColorScheme()
            else -> lightColorScheme()
        },
        content = content,
    )
}

@Composable
fun LanguagePicker(language: String?, onLanguage: (String) -> Unit, modifier: Modifier = Modifier) {
    val options = listOf("en" to R.string.language_english, "it" to R.string.language_italian)
    SingleChoiceSegmentedButtonRow(modifier) {
        options.forEachIndexed { index, (code, name) ->
            val spokenName = stringResource(name)
            SegmentedButton(
                selected = language == code,
                onClick = { if (language != code) onLanguage(code) },
                shape = SegmentedButtonDefaults.itemShape(index, options.size),
                modifier = Modifier.semantics { contentDescription = spokenName },
                icon = {},
            ) { Text(code.uppercase()) }
        }
    }
}

/** The scalloped Material shape that swells with the voice. The Windows app draws the same one. */
@Composable
fun MicCookie(live: Boolean, muted: Boolean, onClick: () -> Unit) {
    var angle by remember { mutableFloatStateOf(0f) }
    var level by remember { mutableFloatStateOf(0f) }
    LaunchedEffect(live, muted) {
        var last = withFrameNanos { it }
        while (true) {
            withFrameNanos { now ->
                val seconds = (now - last) / 1e9f
                last = now
                if (!(live && muted)) angle += seconds * 0.12f
                // Speech peaks sit low on a linear scale; the root spreads them out.
                val target = if (live) sqrt(MicState.level) else 0f
                val speed = if (target > level) 20f else 4f
                level += (target - level) * (seconds * speed).coerceAtMost(1f)
            }
        }
    }

    val colors = MaterialTheme.colorScheme
    val fill by animateColorAsState(
        if (live && muted) colors.surfaceContainerHighest else if (live) colors.primary else colors.primaryContainer,
        label = "fill",
    )
    val ink by animateColorAsState(
        if (live && muted) colors.onSurfaceVariant else if (live) colors.onPrimary else colors.onPrimaryContainer,
        label = "ink",
    )
    val icon = if (!live) R.drawable.ic_usb else if (muted) R.drawable.ic_mic_off else R.drawable.ic_mic

    Box(
        Modifier
            .size(280.dp)
            .clickable(
                interactionSource = remember { MutableInteractionSource() },
                indication = null,
                enabled = live,
                role = Role.Button,
                onClickLabel = stringResource(if (muted) R.string.unmute else R.string.mute),
                onClick = onClick,
            ),
        contentAlignment = Alignment.Center,
    ) {
        Canvas(Modifier.fillMaxSize()) {
            val radius = size.minDimension / 2
            if (live && !muted) {
                drawPath(cookie(center, radius * (0.74f + 0.24f * level), -angle), colors.primaryContainer)
            }
            drawPath(cookie(center, radius * 0.72f, angle), fill)
        }
        Icon(painterResource(icon), contentDescription = null, Modifier.size(88.dp), tint = ink)
    }
}

private fun cookie(center: Offset, radius: Float, angle: Float) = Path().apply {
    val steps = 180
    for (i in 0 until steps) {
        val t = 2 * PI.toFloat() * i / steps
        val r = radius * (0.955f + 0.045f * cos(9 * t))
        val x = center.x + r * cos(t + angle)
        val y = center.y + r * sin(t + angle)
        if (i == 0) moveTo(x, y) else lineTo(x, y)
    }
    close()
}

/** A still version of the same shape, for the welcome pages. */
@Composable
fun IconCookie(@DrawableRes icon: Int) {
    val colors = MaterialTheme.colorScheme
    Box(Modifier.size(180.dp), Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            drawPath(cookie(center, size.minDimension / 2, -0.2f), colors.primaryContainer)
            drawPath(cookie(center, size.minDimension / 2 * 0.76f, 0.1f), colors.primary)
        }
        Icon(painterResource(icon), contentDescription = null, Modifier.size(56.dp), tint = colors.onPrimary)
    }
}

@Composable
fun Card(
    modifier: Modifier = Modifier,
    color: Color = MaterialTheme.colorScheme.surfaceContainer,
    content: @Composable ColumnScope.() -> Unit,
) {
    Surface(modifier, shape = RoundedCornerShape(28.dp), color = color, contentColor = contentColorFor(color)) {
        Column(Modifier.fillMaxWidth().padding(22.dp), Arrangement.spacedBy(14.dp), content = content)
    }
}

@Composable
fun CardTitle(@StringRes text: Int) = Text(stringResource(text), style = MaterialTheme.typography.titleMedium)

@Composable
fun Step(number: Int, @StringRes text: Int) {
    val colors = MaterialTheme.colorScheme
    Row(horizontalArrangement = Arrangement.spacedBy(14.dp)) {
        Box(Modifier.size(28.dp).background(colors.primaryContainer, CircleShape), Alignment.Center) {
            Text("$number", style = MaterialTheme.typography.labelLarge, color = colors.onPrimaryContainer)
        }
        Text(
            stringResource(text),
            Modifier.padding(top = 4.dp),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.onSurfaceVariant,
        )
    }
}
