package io.github.andreche42.micmate

import android.os.Build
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
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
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
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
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
fun MicMateScreen(
    link: Link,
    muted: Boolean,
    language: String?,
    micAllowed: Boolean,
    batteryLimited: Boolean,
    onMicClick: () -> Unit,
    onStart: () -> Unit,
    onStop: () -> Unit,
    onFixBattery: () -> Unit,
    onLanguage: (String) -> Unit,
) {
    val (title, detail) = when {
        !micAllowed -> R.string.permission_title to R.string.permission_detail
        link == Link.Off -> R.string.off_title to R.string.off_detail
        link == Link.Waiting -> R.string.waiting_title to R.string.waiting_detail
        link == Link.MicError -> R.string.mic_error_title to R.string.mic_error_detail
        muted -> R.string.muted_title to R.string.muted_detail
        else -> R.string.live_title to R.string.live_detail
    }

    Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.surface) {
        Column(
            Modifier
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .safeDrawingPadding()
                .padding(24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            LanguagePicker(language, onLanguage, Modifier.align(Alignment.End))
            MicCookie(link == Link.Live, muted, onMicClick)
            Spacer(Modifier.height(16.dp))
            Text(
                stringResource(title),
                style = MaterialTheme.typography.headlineLarge,
                fontWeight = FontWeight.SemiBold,
                textAlign = TextAlign.Center,
            )
            Spacer(Modifier.height(8.dp))
            Text(
                stringResource(detail),
                style = MaterialTheme.typography.bodyLarge,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                textAlign = TextAlign.Center,
            )
            Spacer(Modifier.height(24.dp))
            when {
                !micAllowed -> Button(onStart) { Text(stringResource(R.string.allow)) }
                link == Link.Off -> Button(onStart) { Text(stringResource(R.string.start)) }
                else -> FilledTonalButton(onStop) { Text(stringResource(R.string.stop)) }
            }
            Spacer(Modifier.height(24.dp))
            Column(Modifier.widthIn(max = 520.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                if (micAllowed && batteryLimited) BatteryCard(onFixBattery)
                if (micAllowed && link == Link.Waiting) StepsCard()
            }
        }
    }
}

@Composable
private fun LanguagePicker(language: String?, onLanguage: (String) -> Unit, modifier: Modifier) {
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
private fun MicCookie(live: Boolean, muted: Boolean, onClick: () -> Unit) {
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

@Composable
private fun BatteryCard(onFix: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    Surface(shape = RoundedCornerShape(28.dp), color = colors.tertiaryContainer, contentColor = colors.onTertiaryContainer) {
        Column(Modifier.fillMaxWidth().padding(22.dp)) {
            Text(stringResource(R.string.battery_title), style = MaterialTheme.typography.titleMedium)
            Spacer(Modifier.height(4.dp))
            Text(stringResource(R.string.battery_detail), style = MaterialTheme.typography.bodyMedium)
            Spacer(Modifier.height(12.dp))
            Button(onFix) { Text(stringResource(R.string.battery_action)) }
        }
    }
}

@Composable
private fun StepsCard() {
    val colors = MaterialTheme.colorScheme
    Surface(shape = RoundedCornerShape(28.dp), color = colors.surfaceContainer) {
        Column(Modifier.fillMaxWidth().padding(22.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            Text(stringResource(R.string.steps_title), style = MaterialTheme.typography.titleMedium)
            listOf(R.string.step_1, R.string.step_2, R.string.step_3, R.string.step_4)
                .forEachIndexed { index, step -> Step(index + 1, step) }
        }
    }
}

@Composable
private fun Step(number: Int, @StringRes text: Int) {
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
