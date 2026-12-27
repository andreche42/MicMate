package io.github.andreche42.micmate

import kotlinx.coroutines.flow.MutableStateFlow

enum class Link { Off, Waiting, Live, MicError }

/** What the service is doing, shared with the screen. Both live in the same process. */
object MicState {
    val link = MutableStateFlow(Link.Off)
    val muted = MutableStateFlow(false)

    /** Loudness of the latest audio, 0 to 1. */
    @Volatile
    var level = 0f
}
