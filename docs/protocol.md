# How the phone and the PC talk

All it needs is a reliable byte stream. Today that is the USB cable: `adb forward` carries a local
port on the PC to the `localabstract:micmate` socket on the phone. Numbers are big-endian; audio
samples are not.

**From the phone, once, when the PC connects**

| Bytes | Content |
| --- | --- |
| 8 | `MICMATE1` |
| 4 | samples per second |
| 4 | the phone's wallpaper colour (ARGB), or 0 if it has none |
| 2 + n | the phone's name in UTF-8, after its length |

**Then, from the phone, packets** made of a type (1 byte), a length (2 bytes) and the content

| Type | Content |
| --- | --- |
| 1 | mono audio, signed 16-bit little-endian, 10 ms per packet |
| 2 | 1 when the microphone is muted, 0 when it is live |

Audio never stops: a muted phone sends silence. If nothing arrives for 4 seconds, the PC closes the
connection and tries again.

**From the PC**, one byte at a time: 1 mutes the microphone, 0 unmutes it.
