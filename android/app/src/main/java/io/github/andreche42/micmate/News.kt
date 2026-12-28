package io.github.andreche42.micmate

import android.content.Context
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.core.content.edit

/**
 * What changed in this version, shown once after an update. The texts are in the repository's
 * news folder, and the Windows app shows the same ones.
 */
object News {
    private const val KEY_SEEN = "news_seen"

    fun version(context: Context): String =
        context.packageManager.getPackageInfo(context.packageName, 0).versionName.orEmpty()

    fun isUnread(context: Context): Boolean = preferences(context).getString(KEY_SEEN, null) != version(context)

    fun markRead(context: Context) = preferences(context).edit { putString(KEY_SEEN, version(context)) }

    /** One line is one paragraph. The heading is left out, because the dialog has its own. */
    fun read(context: Context, language: String): List<String> =
        context.assets.open("$language.md").bufferedReader().readLines()
            .filter { it.isNotBlank() && !it.startsWith("#") }

    private fun preferences(context: Context) = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
}

@Composable
fun NewsDialog(language: String, onDone: () -> Unit) {
    val context = LocalContext.current
    val paragraphs = remember(language) { News.read(context, language) }
    AlertDialog(
        onDismissRequest = onDone,
        confirmButton = { Button(onDone) { Text(stringResource(R.string.news_done)) } },
        title = { Text(stringResource(R.string.news_title, News.version(context))) },
        text = {
            Column(
                Modifier.verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                paragraphs.forEach { Paragraph(it) }
            }
        },
    )
}

@Composable
private fun Paragraph(line: String) {
    val colors = MaterialTheme.colorScheme
    val text = buildAnnotatedString {
        // Every other part, split at **, is bold.
        line.removePrefix("- ").split("**").forEachIndexed { index, part ->
            if (index % 2 == 0) append(part)
            else withStyle(SpanStyle(colors.onSurface, fontWeight = FontWeight.SemiBold)) { append(part) }
        }
    }
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        if (line.startsWith("- ")) {
            Box(Modifier.padding(top = 7.dp).size(8.dp).background(colors.primary, CircleShape))
        }
        Text(text, style = MaterialTheme.typography.bodyMedium)
    }
}
