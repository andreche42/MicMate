package io.github.andreche42.micmate

import android.content.Context
import android.os.Build
import android.provider.Settings

/** The name the owner gave the phone, or its model. */
fun deviceName(context: Context): String =
    Settings.Global.getString(context.contentResolver, Settings.Global.DEVICE_NAME)?.takeIf { it.isNotBlank() }
        ?: Build.MODEL

/** The wallpaper colour behind Material You, or 0 before Android 12. */
fun wallpaperColor(context: Context): Int =
    if (Build.VERSION.SDK_INT >= 31) context.getColor(android.R.color.system_accent1_500) else 0
