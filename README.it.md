<div align="center">

<img src="docs/images/logo.svg" width="128" alt="Logo di MicMate">

# MicMate

**Il tuo telefono Android, come microfono del PC Windows.**<br>
Collega il cavo USB e parla. Funziona in Discord, nei giochi, ovunque.

[![Build](https://github.com/andreche42/MicMate/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/andreche42/MicMate/actions/workflows/build.yml)
[![Licenza AGPL v3](docs/images/badges/licenza.svg)](LICENSE)
[![Windows 11](docs/images/badges/windows-11.svg)](#-installazione)
[![Windows 10](docs/images/badges/windows-10.svg)](#-installazione)
[![Android 8+](docs/images/badges/android.svg)](#-installazione)
[![C#](docs/images/badges/csharp.svg)](pc)
[![Kotlin](docs/images/badges/kotlin.svg)](android)

[English](README.md) · **Italiano**

[![Scarica per Windows](docs/images/scarica-windows.svg)](https://github.com/andreche42/MicMate/releases/latest/download/MicMateSetup.exe)
&nbsp;
[![Scarica per Android](docs/images/scarica-android.svg)](https://github.com/andreche42/MicMate/releases/latest/download/MicMate.apk)

[Sito](https://andreche42.github.io/MicMate/) · [Installazione](#-installazione) · [Aiuto](#-se-qualcosa-non-va) · [Compilalo da te](#-compilalo-da-te)

<br>

**Sul PC**

<img src="docs/images/setup.png" width="23%" alt="L'installer di MicMate">
<img src="docs/images/windows-connect.png" width="23%" alt="Come collegare il telefono">
<img src="docs/images/windows-live-dark.png" width="23%" alt="Un telefono collegato, tema scuro">
<img src="docs/images/windows-settings.png" width="23%" alt="Le impostazioni sul PC">

**Sul telefono**

<img src="docs/images/android-welcome.png" width="20%" alt="La pagina di benvenuto">
<img src="docs/images/android-live.png" width="20%" alt="Il telefono in uso come microfono">
<img src="docs/images/android-settings.png" width="20%" alt="Le impostazioni sul telefono">
<img src="docs/images/android-dark.png" width="20%" alt="In attesa del PC, tema scuro">

</div>

## ✨ Funzioni

- 🔌 **USB, non Wi-Fi.** Niente codici, niente problemi di rete, niente interruzioni se il router è occupato.
- 📦 **Un solo installer per tutto.** MicMate, il collegamento USB e il driver del microfono virtuale, in un colpo.
- 📲 **Si installa da solo sul telefono.** Il PC installa l'app Android attraverso il cavo e la apre per te.
- 🌙 **Funziona a schermo spento.** Blocca il telefono, appoggialo e continua a parlare.
- 🪟 **Non dà fastidio.** Chiudi la finestra e MicMate continua a funzionare in background, dalla sua icona vicino all'orologio di Windows.
- 🔁 **Si ricollega da solo.** Stacca il cavo, riattaccalo e sei di nuovo in voce.
- 🎙️ **Muto da entrambi i lati.** Clicca il microfono sul PC, o toccalo sul telefono.
- 🎛️ **Tutto l'essenziale.** Scegli il microfono, alza il volume fino al 300%, riduci il rumore, elimina l'eco. Dal telefono o dal PC.
- 🎧 **Ascoltati.** Fai risentire la tua voce sul PC per controllare come arriva.
- 🔄 **Aggiornamenti automatici.** L'app per PC scarica le nuove versioni da GitHub e aggiorna il telefono dal cavo. Tutte e due ti dicono cosa c'è di nuovo. Puoi disattivarli.
- 🎨 **Material You.** L'app sul telefono prende i colori dal tuo sfondo, e quella sul PC si abbina al telefono.
- 🌍 **Italiano e inglese**, da cambiare quando vuoi in entrambe le app.
- 🔒 **Privato.** La tua voce passa solo dal cavo. Le app usano internet per una cosa sola: cercare aggiornamenti su GitHub.

## 🚀 Installazione

1. Scarica **MicMateSetup.exe** dalla [pagina delle versioni](https://github.com/andreche42/MicMate/releases), aprilo e premi **Installa**.<br>
   MicMate non è firmato con un certificato a pagamento, quindi Windows può dire che non lo riconosce. Scegli **Ulteriori informazioni**, poi **Esegui comunque**.
2. Sul telefono attiva il **Debug USB**. Si fa una volta sola:
   - in **Impostazioni › Info sul telefono** tocca 7 volte **Numero build**;
   - cerca **Debug USB** nelle Impostazioni e attivalo.
3. Collega il telefono al PC. Quando lo chiede, spunta **Consenti sempre** e tocca **Consenti**.
4. MicMate si installa e si apre da solo sul telefono. Consenti il microfono e sei in voce.
5. In Discord, o nelle impostazioni audio del gioco, scegli **CABLE Output** come microfono.

Da lì in poi basta aprire MicMate sul PC e collegare il cavo. Se chiudi la finestra resta attivo: per fermarlo clicca con il tasto destro la sua icona vicino all'orologio e scegli **Esci**.

<details>
<summary><b>Preferisci installare tu l'app Android?</b></summary>
<br>

Scarica **MicMate.apk** dalla [pagina delle versioni](https://github.com/andreche42/MicMate/releases), aprilo sul telefono e consenti l'installazione.
Il Debug USB serve comunque, perché è quello che porta l'audio attraverso il cavo.

</details>

## 🩹 Se qualcosa non va

| Cosa succede | Cosa fare |
| --- | --- |
| Il PC non vede il telefono | Prova un altro cavo: molti caricano e basta. Poi controlla che il Debug USB sia ancora attivo. |
| Il telefono blocca l'installazione | Su Xiaomi, Redmi e Poco attiva anche **Installa tramite USB**, subito sotto Debug USB. |
| L'audio si ferma a schermo spento | In MicMate sul telefono apri le **Impostazioni** e tocca **Consenti in background**. |
| Discord non mostra CABLE Output | Riavvia il PC una volta, poi riavvia Discord. |
| La tua voce si sente anche nell'audio dello schermo condiviso | Aggiorna MicMate e spegni **Ascoltati**. Poi, nelle impostazioni audio classiche di Windows, apri le proprietà di **CABLE Input**, vai su **Avanzate** e consenti alle applicazioni il controllo esclusivo. |

## 🧠 Come funziona

<img src="docs/images/how-it-works.it.svg" alt="Dal telefono, con il cavo USB, a MicMate sul PC, al microfono virtuale, a Discord e ai giochi">

Il telefono manda audio a 48 kHz non compresso ogni 10 ms. Il PC ne tiene da parte circa 50 ms, così un singhiozzo non diventa un buco, e lo manda a un microfono virtuale.
I dettagli sono in [docs/protocol.md](docs/protocol.md), in inglese.

## 🛠️ Compilalo da te

| Cartella | Cosa c'è | Strumenti |
| --- | --- | --- |
| [`android/`](android) | L'app per il telefono: Kotlin e Jetpack Compose | JDK 21, Android SDK 36 |
| [`pc/`](pc) | L'app per Windows e il suo installer: C# e Avalonia | .NET 10 |

```powershell
cd android; ./gradlew assembleRelease; cd ..
./scripts/build-payload.ps1 -Apk android/app/build/outputs/apk/release/app-release.apk
dotnet publish pc/MicMate.App -c Release -r win-x64 -o dist/publish
```

`dist/publish/MicMate.exe` è sia l'app sia il suo installer. I test si lanciano con `dotnet test pc`.

## 📄 Licenza

MicMate è software libero con licenza [GNU AGPL 3.0](LICENSE).

L'installer contiene anche software di altri, con condizioni proprie: vedi [THIRD-PARTY.md](THIRD-PARTY.md).
In particolare, il microfono virtuale è **VB-CABLE** di VB-Audio e non è coperto dalla licenza di MicMate.
Origine di VB-CABLE: [www.vb-cable.com](https://www.vb-cable.com). VB-CABLE è donationware: ogni contributo è benvenuto.
