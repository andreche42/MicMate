# How the phone and the PC talk

All it needs is a reliable byte stream. Today that is the USB cable: `adb forward` carries a local
port on the PC to the `localabstract:micmate` socket on the phone. Numbers are big-endian; audio
samples are not.

**From the phone, once, when the PC connects**

| Bytes | Content |
| --- | --- |
| 8 | `MICMATE1` |
| 4 | samples per second |
| 4 | the phone's wallpaper color (ARGB), or 0 if it has none |
| 2 + n | the phone's name in UTF-8, after its length |

The last digit is the protocol version. It only goes up when an older app could not cope: unknown packets,
commands and JSON fields are ignored instead. The PC updates a phone that is too old, and asks to be
updated itself when the phone is newer.

**Then, from the phone, packets** made of a type (1 byte), a length (2 bytes) and the content

| Type | Content |
| --- | --- |
| 1 | mono audio, signed 16-bit little-endian, 10 ms per packet |
| 2 | 1 when the microphone is muted, 0 when it is live |
| 3 | the phone's settings in JSON, on connecting and after every change |

```json
{
  "mics": [{ "id": 0, "kind": "auto", "name": "" }, { "id": 7, "kind": "bottom", "name": "" }],
  "mic": 0, "volume": 100, "reduceNoise": false, "cancelEcho": false, "autoVolume": null
}
```

A switch is `null` when the phone doesn't have that feature.

Audio never stops: a muted phone sends silence. If nothing arrives for 4 seconds, the PC closes the
connection and tries again.

**From the PC, commands** made of a type (1 byte) and a value (4 bytes)

| Type | Value |
| --- | --- |
| 1 | 1 mutes the microphone, 0 unmutes it |
| 2 | id of the microphone to use |
| 3, 4, 5 | 1 or 0 for noise reduction, automatic volume, echo cancellation |
| 6 | volume in percent, 0 to 300 |

The phone keeps the settings and answers with a type 3 packet, so both sides always show the same.
