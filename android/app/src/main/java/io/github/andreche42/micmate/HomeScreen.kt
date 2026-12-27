package io.github.andreche42.micmate

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle

@Composable
fun HomeScreen(
    setup: PhoneSetup,
    onStart: () -> Unit,
    onStop: () -> Unit,
    onSettings: () -> Unit,
    onUpdate: () -> Unit,
) {
    val link by MicState.link.collectAsStateWithLifecycle()
    val muted by MicState.muted.collectAsStateWithLifecycle()
    val update by Updater.ready.collectAsStateWithLifecycle()
    val (title, detail) = when {
        !setup.micAllowed -> R.string.permission_title to R.string.permission_detail
        link == Link.Off -> R.string.off_title to R.string.off_detail
        link == Link.Waiting -> R.string.waiting_title to R.string.waiting_detail
        link == Link.MicError -> R.string.mic_error_title to R.string.mic_error_detail
        muted -> R.string.muted_title to R.string.muted_detail
        else -> R.string.live_title to R.string.live_detail
    }

    Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.surface) {
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).safeDrawingPadding().padding(24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            IconButton(onSettings, Modifier.align(Alignment.End)) {
                Icon(painterResource(R.drawable.ic_settings), stringResource(R.string.settings))
            }
            MicCookie(link == Link.Live, muted) { MicState.muted.value = !muted }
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
                !setup.micAllowed -> Button(onStart) { Text(stringResource(R.string.allow)) }
                link == Link.Off -> Button(onStart) { Text(stringResource(R.string.start)) }
                else -> FilledTonalButton(onStop) { Text(stringResource(R.string.stop)) }
            }
            update?.let {
                Spacer(Modifier.height(24.dp))
                Card(Modifier.widthIn(max = 520.dp), MaterialTheme.colorScheme.tertiaryContainer) {
                    Text(stringResource(R.string.update_title, it.version), style = MaterialTheme.typography.titleMedium)
                    Text(
                        stringResource(if (it.failed) R.string.update_failed else R.string.update_detail),
                        style = MaterialTheme.typography.bodyMedium,
                    )
                    Button(onUpdate) { Text(stringResource(R.string.update_now)) }
                }
            }
            if (link == Link.Waiting && !setup.usbDebugging) {
                Spacer(Modifier.height(24.dp))
                Card(Modifier.widthIn(max = 520.dp)) {
                    CardTitle(R.string.steps_title)
                    listOf(R.string.step_1, R.string.step_2, R.string.step_3, R.string.step_4)
                        .forEachIndexed { index, step -> Step(index + 1, step) }
                }
            }
        }
    }
}
