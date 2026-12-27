package io.github.andreche42.micmate

import androidx.activity.compose.BackHandler
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/** Shown once: language, microphone, screen off and USB debugging, one page each. */
@Composable
fun WelcomeScreen(
    setup: PhoneSetup,
    language: String?,
    onLanguage: (String) -> Unit,
    onAllowMic: () -> Unit,
    onFixBattery: () -> Unit,
    onOpenAbout: () -> Unit,
    onOpenDeveloper: () -> Unit,
    onDone: () -> Unit,
) {
    var page by rememberSaveable { mutableIntStateOf(0) }
    BackHandler(page > 0) { page-- }

    Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.surface) {
        Column(Modifier.fillMaxSize().safeDrawingPadding().padding(24.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            AnimatedContent(page, Modifier.weight(1f).widthIn(max = 520.dp), label = "page") { shown ->
                Column(
                    Modifier.fillMaxSize().verticalScroll(rememberScrollState()),
                    Arrangement.spacedBy(16.dp, Alignment.CenterVertically),
                    Alignment.CenterHorizontally,
                ) {
                    when (shown) {
                        0 -> {
                            Page(R.drawable.ic_mic, R.string.welcome_title, R.string.welcome_detail)
                            LanguagePicker(language, onLanguage)
                        }
                        1 -> {
                            Page(R.drawable.ic_mic, R.string.permission_title, R.string.permission_detail)
                            if (setup.micAllowed) Done(R.string.mic_done)
                            else Button(onAllowMic) { Text(stringResource(R.string.allow)) }
                        }
                        2 -> {
                            Page(R.drawable.ic_moon, R.string.battery_title, R.string.battery_detail)
                            if (setup.batteryExempt) Done(R.string.battery_done)
                            else Button(onFixBattery) { Text(stringResource(R.string.battery_action)) }
                        }
                        else -> {
                            Page(R.drawable.ic_usb, R.string.usb_title, R.string.usb_detail)
                            if (setup.usbDebugging) {
                                Done(R.string.usb_done)
                            } else {
                                Card {
                                    Step(1, R.string.usb_step_1)
                                    Step(2, R.string.usb_step_2)
                                }
                                if (setup.developer) Button(onOpenDeveloper) { Text(stringResource(R.string.usb_open_developer)) }
                                else Button(onOpenAbout) { Text(stringResource(R.string.usb_open_about)) }
                            }
                        }
                    }
                }
            }

            Row(Modifier.widthIn(max = 520.dp).fillMaxWidth().padding(top = 16.dp), verticalAlignment = Alignment.CenterVertically) {
                Dots(page, Modifier.weight(1f))
                val ready = when (page) {
                    1 -> setup.micAllowed
                    2 -> setup.batteryExempt
                    3 -> setup.usbDebugging
                    else -> true
                }
                val next: () -> Unit = { if (page == LAST_PAGE) onDone() else page += 1 }
                // Skipping stays possible, but the page's own button is the one that stands out.
                if (!ready) TextButton(next) { Text(stringResource(R.string.skip)) }
                else Button(next) { Text(stringResource(if (page == LAST_PAGE) R.string.finish else R.string.next)) }
            }
        }
    }
}

private const val LAST_PAGE = 3

@Composable
private fun Page(@DrawableRes icon: Int, @StringRes title: Int, @StringRes detail: Int) {
    IconCookie(icon)
    Text(
        stringResource(title),
        style = MaterialTheme.typography.headlineLarge,
        fontWeight = FontWeight.SemiBold,
        textAlign = TextAlign.Center,
    )
    Text(
        stringResource(detail),
        style = MaterialTheme.typography.bodyLarge,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        textAlign = TextAlign.Center,
    )
}

@Composable
private fun Done(@StringRes text: Int) {
    val colors = MaterialTheme.colorScheme
    Surface(shape = RoundedCornerShape(28.dp), color = colors.secondaryContainer) {
        Row(Modifier.padding(20.dp, 16.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
            Icon(painterResource(R.drawable.ic_check), contentDescription = null)
            Text(stringResource(text), style = MaterialTheme.typography.bodyLarge)
        }
    }
}

@Composable
private fun Dots(current: Int, modifier: Modifier) {
    val colors = MaterialTheme.colorScheme
    Row(modifier, Arrangement.spacedBy(6.dp)) {
        for (i in 0..LAST_PAGE) {
            val width by animateDpAsState(if (i == current) 24.dp else 8.dp, label = "dot")
            Box(Modifier.size(width, 8.dp).background(if (i == current) colors.primary else colors.outlineVariant, CircleShape))
        }
    }
}
