<div align="center">

<img src="docs/images/logo.svg" width="128" alt="MicMate logo">

# MicMate

**Turn your Android phone into a microphone for your Windows PC.**<br>
Plug in the USB cable and talk. It works in Discord, in games, and in any other app.

[![Build](https://github.com/andreche42/MicMate/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/andreche42/MicMate/actions/workflows/build.yml)
[![License AGPL v3](docs/images/badges/license.svg)](LICENSE)
[![Windows 11](docs/images/badges/windows-11.svg)](#-install)
[![Windows 10](docs/images/badges/windows-10.svg)](#-install)
[![Android 8+](docs/images/badges/android.svg)](#-install)
[![C#](docs/images/badges/csharp.svg)](pc)
[![Kotlin](docs/images/badges/kotlin.svg)](android)

**English** · [Italiano](README.it.md)

[![Download for Windows](docs/images/download-windows.svg)](https://github.com/andreche42/MicMate/releases/latest/download/MicMateSetup.exe)
&nbsp;
[![Download for Android](docs/images/download-android.svg)](https://github.com/andreche42/MicMate/releases/latest/download/MicMate.apk)

[Website](https://andreche42.github.io/MicMate/) · [Install](#-install) · [Help](#-if-something-is-wrong) · [Build it yourself](#-build-it-yourself)

<br>

**On your PC**

<img src="docs/images/setup.png" width="23%" alt="The MicMate installer">
<img src="docs/images/windows-connect.png" width="23%" alt="How to connect the phone">
<img src="docs/images/windows-live-dark.png" width="23%" alt="A phone connected, in dark theme">
<img src="docs/images/windows-settings.png" width="23%" alt="Settings on the PC">

**On your phone**

<img src="docs/images/android-welcome.png" width="20%" alt="The welcome page">
<img src="docs/images/android-live.png" width="20%" alt="The phone in use as a microphone">
<img src="docs/images/android-settings.png" width="20%" alt="Settings on the phone">
<img src="docs/images/android-dark.png" width="20%" alt="Waiting for the PC, in dark theme">

</div>

## ✨ Features

- 🔌 **USB, not Wi-Fi.** No pairing codes, no network trouble, no dropouts when the router is busy.
- 📦 **One installer for everything.** MicMate, USB support and the virtual microphone driver, all at once.
- 📲 **Sets up your phone for you.** The PC installs the Android app over the cable and opens it.
- 🌙 **Works with the screen off.** Lock the phone, put it down and keep talking.
- 🪟 **Stays out of the way.** Close the window and MicMate keeps working in the background, from its icon next to the Windows clock.
- 🔁 **Reconnects by itself.** Unplug the cable, plug it back in, and you're live again.
- 🎙️ **Mute from either side.** Click the microphone on the PC, or tap it on the phone.
- 🎛️ **All the basics.** Choose the microphone, set the volume up to 300%, reduce noise, cancel echo. Change them on the phone or on the PC.
- 🎧 **Hear yourself.** Play your voice back on the PC to check how you sound.
- 🔄 **Automatic updates.** The PC app downloads new versions from GitHub and updates the phone through the cable. Both apps tell you what's new. You can turn this off.
- 🎨 **Material You.** The phone app takes its colors from your wallpaper, and the PC app matches the phone.
- 🌍 **English and Italian**, which you can switch at any time in both apps.
- 🔒 **Private.** Your voice only travels through the cable. The apps use the internet for one thing: checking GitHub for updates.

## 🚀 Install

1. Download **MicMateSetup.exe** from the [releases page](https://github.com/andreche42/MicMate/releases), open it and press **Install**.<br>
   MicMate isn't signed with a paid certificate, so Windows may say it doesn't recognize it. Choose **More info**, then **Run anyway**.
2. On the phone, turn on **USB debugging**. You only need to do this once:
   - in **Settings › About phone**, tap **Build number** 7 times;
   - search for **USB debugging** in Settings and turn it on.
3. Plug the phone into the PC. When it asks, check **Always allow** and tap **Allow**.
4. MicMate installs and opens itself on the phone. Allow the microphone, and you're live.
5. In Discord, or in your game's audio settings, choose **CABLE Output** as the microphone.

From then on, just open MicMate on the PC and plug in the cable. Closing the window leaves it running: to stop it, right-click its icon next to the clock and choose **Quit**.

<details>
<summary><b>Prefer to install the Android app yourself?</b></summary>
<br>

Download **MicMate.apk** from the [releases page](https://github.com/andreche42/MicMate/releases), open it on the phone and allow the install.
USB debugging is still needed, because it is what carries the sound through the cable.

</details>

## 🩹 If something is wrong

| What happens | What to do |
| --- | --- |
| The PC doesn't see the phone | Try another cable: many only charge. Then make sure USB debugging is still on. |
| The phone blocks the install | On Xiaomi, Redmi and Poco, also turn on **Install via USB**, right below USB debugging. |
| The sound stops with the screen off | In MicMate on the phone, open **Settings** and tap **Allow in background**. |
| Discord doesn't show CABLE Output | Restart the PC once, then restart Discord. |
| Your voice is also in the sound of your shared screen | Update MicMate and turn off **Hear yourself**. Then, in Windows' classic sound settings, open the properties of **CABLE Input**, go to **Advanced** and allow applications to take exclusive control. |

## 🧠 How it works

<img src="docs/images/how-it-works.svg" alt="From the phone, over the USB cable, to MicMate on the PC, to the virtual microphone, to Discord and games">

The phone sends uncompressed 48 kHz audio every 10 ms. The PC buffers about 50 ms, so a hiccup doesn't turn into a gap, and plays it into a virtual microphone.
The details are in [docs/protocol.md](docs/protocol.md).

## 🛠️ Build it yourself

| Folder | What's inside | Tools |
| --- | --- | --- |
| [`android/`](android) | The phone app: Kotlin and Jetpack Compose | JDK 21, Android SDK 36 |
| [`pc/`](pc) | The Windows app and its installer: C# and Avalonia | .NET 10 |

```powershell
cd android; ./gradlew assembleRelease; cd ..
./scripts/build-payload.ps1 -Apk android/app/build/outputs/apk/release/app-release.apk
dotnet publish pc/MicMate.App -c Release -r win-x64 -o dist/publish
```

`dist/publish/MicMate.exe` is both the app and its installer. Run the tests with `dotnet test pc`.

## 📄 License

MicMate is free software under the [GNU AGPL 3.0](LICENSE).

The installer also includes third-party software under its own terms: see [THIRD-PARTY.md](THIRD-PARTY.md).
In particular, the virtual microphone is **VB-CABLE** by VB-Audio, which is not covered by MicMate's license.
The origin of VB-CABLE: [www.vb-cable.com](https://www.vb-cable.com). VB-CABLE is a donationware, all participations are welcome.
