package io.github.andreche42.micmate

import android.media.audiofx.AcousticEchoCanceler
import android.media.audiofx.AutomaticGainControl
import android.media.audiofx.NoiseSuppressor
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Slider
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import kotlin.math.roundToInt

@Composable
fun SettingsScreen(
    batteryExempt: Boolean,
    language: String?,
    onLanguage: (String) -> Unit,
    onFixBattery: () -> Unit,
    onBack: () -> Unit,
) {
    val options by MicSettings.options.collectAsStateWithLifecycle()
    val mics by MicSettings.mics.collectAsStateWithLifecycle()

    Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.surface) {
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).safeDrawingPadding().padding(24.dp),
            Arrangement.spacedBy(12.dp),
            Alignment.CenterHorizontally,
        ) {
            Row(Modifier.widthIn(max = 520.dp).fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                IconButton(onBack) { Icon(painterResource(R.drawable.ic_back), stringResource(R.string.back)) }
                Text(
                    stringResource(R.string.settings),
                    Modifier.padding(start = 8.dp),
                    style = MaterialTheme.typography.headlineMedium,
                    fontWeight = FontWeight.SemiBold,
                )
            }

            val width = Modifier.widthIn(max = 520.dp)
            Card(width) {
                CardTitle(R.string.mic_section)
                MicList(mics, MicSettings.selected(options, mics))
                Volume(options.volume)
            }
            Card(width) {
                CardTitle(R.string.voice_section)
                SwitchRow(
                    R.string.noise_title, R.string.noise_detail, options.reduceNoise, NoiseSuppressor.isAvailable(),
                ) { on -> MicSettings.change { it.copy(reduceNoise = on) } }
                SwitchRow(
                    R.string.echo_title, R.string.echo_detail, options.cancelEcho, AcousticEchoCanceler.isAvailable(),
                ) { on -> MicSettings.change { it.copy(cancelEcho = on) } }
                SwitchRow(
                    R.string.auto_volume_title, R.string.auto_volume_detail, options.autoVolume,
                    AutomaticGainControl.isAvailable(),
                ) { on -> MicSettings.change { it.copy(autoVolume = on) } }
            }
            Card(width) {
                CardTitle(R.string.battery_title)
                Text(
                    stringResource(if (batteryExempt) R.string.battery_done else R.string.battery_detail),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                if (!batteryExempt) FilledTonalButton(onFixBattery) { Text(stringResource(R.string.battery_action)) }
            }
            Card(width) {
                val context = LocalContext.current
                var automatic by remember { mutableStateOf(Updater.isAutomatic(context)) }
                SwitchRow(R.string.updates_title, R.string.updates_detail, automatic, available = true) { on ->
                    Updater.setAutomatic(context, on)
                    automatic = on
                }
            }
            Card(width) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.weight(1f)) { CardTitle(R.string.language) }
                    LanguagePicker(language, onLanguage)
                }
            }
        }
    }
}

@Composable
private fun MicList(mics: List<Mic>, selected: Mic) {
    Column(Modifier.selectableGroup()) {
        mics.forEach { mic ->
            val kind = stringResource(
                when (mic.kind) {
                    Mic.AUTO -> R.string.mic_auto
                    "bottom" -> R.string.mic_bottom
                    "back" -> R.string.mic_back
                    "wired" -> R.string.mic_wired
                    "usb" -> R.string.mic_usb
                    else -> R.string.mic_builtin
                },
            )
            Row(
                Modifier
                    .fillMaxWidth()
                    .heightIn(min = 48.dp)
                    .selectable(mic.key == selected.key, role = Role.RadioButton) {
                        MicSettings.change { it.copy(mic = mic.key) }
                    },
                Arrangement.spacedBy(12.dp),
                Alignment.CenterVertically,
            ) {
                RadioButton(mic.key == selected.key, onClick = null)
                Text(if (mic.name.isEmpty()) kind else "$kind (${mic.name})", style = MaterialTheme.typography.bodyLarge)
            }
        }
    }
}

@Composable
private fun Volume(volume: Int) {
    val label = stringResource(R.string.volume)
    Column {
        Row {
            Text(label, Modifier.weight(1f), style = MaterialTheme.typography.bodyLarge)
            Text(stringResource(R.string.percent, volume), color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        Slider(
            volume.toFloat(),
            { value -> MicSettings.change { it.copy(volume = value.roundToInt()) } },
            Modifier.semantics { contentDescription = label },
            valueRange = 0f..MicSettings.MAX_VOLUME.toFloat(),
        )
    }
}

@Composable
private fun SwitchRow(
    @StringRes title: Int,
    @StringRes detail: Int,
    checked: Boolean,
    available: Boolean,
    onChange: (Boolean) -> Unit,
) {
    Row(
        Modifier.fillMaxWidth().toggleable(checked && available, available, Role.Switch, onChange),
        Arrangement.spacedBy(16.dp),
        Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(stringResource(title), style = MaterialTheme.typography.bodyLarge)
            Text(
                stringResource(if (available) detail else R.string.not_offered),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        Switch(checked && available, onCheckedChange = null, enabled = available)
    }
}
