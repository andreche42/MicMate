package io.github.andreche42.micmate

import android.content.Context
import android.content.res.Configuration
import androidx.core.content.edit
import java.util.Locale
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow

/**
 * English or Italian. Starts from the phone's language and then keeps the user's choice.
 * Android has its own per-app setting only since version 13, so MicMate does it itself.
 */
object Language {
    private const val KEY = "language"
    private val current = MutableStateFlow<String?>(null)

    fun observe(context: Context): StateFlow<String?> {
        if (current.value == null) {
            val system = if (Locale.getDefault().language == "it") "it" else "en"
            current.value = preferences(context).getString(KEY, system)
        }
        return current
    }

    fun choose(context: Context, language: String) {
        preferences(context).edit { putString(KEY, language) }
        current.value = language
    }

    /** The same context, but with its texts in the chosen language. */
    fun wrap(context: Context): Context {
        val configuration = Configuration(context.resources.configuration)
        configuration.setLocale(Locale.forLanguageTag(observe(context).value!!))
        return context.createConfigurationContext(configuration)
    }

    private fun preferences(context: Context) = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
}
