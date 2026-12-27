<div align="center">

<img src="docs/images/logo.svg" width="128" alt="Logo di MicMate">

# MicMate

**Il tuo telefono Android, come microfono del PC Windows.**<br>
Collega il cavo USB e parla. Funziona in Discord, nei giochi, ovunque.

[![Build](https://img.shields.io/github/actions/workflow/status/andreche42/MicMate/build.yml?branch=main&style=for-the-badge&label=build&color=65558F)](https://github.com/andreche42/MicMate/actions/workflows/build.yml)
[![Licenza](https://img.shields.io/badge/licenza-AGPL--3.0-65558F?style=for-the-badge)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-65558F?style=for-the-badge)](#-installazione)
[![Android](https://img.shields.io/badge/Android-8%2B-65558F?style=for-the-badge&logo=android&logoColor=white)](#-installazione)

[English](README.md) · **Italiano**

[**Scarica**](https://github.com/andreche42/MicMate/releases) · [Installazione](#-installazione) · [Aiuto](#-se-qualcosa-non-va) · [Compilalo da te](#-compilalo-da-te)

<br>

<img src="docs/images/setup.png" width="270" alt="L'installer di MicMate su Windows">
&nbsp;
<img src="docs/images/windows-connect.png" width="270" alt="MicMate per Windows mostra come collegare il telefono">
&nbsp;
<img src="docs/images/windows-live-dark.png" width="270" alt="MicMate per Windows con un telefono collegato, tema scuro">

</div>

## ✨ Funzioni

- 🔌 **USB, non Wi-Fi.** Niente codici, niente problemi di rete, niente interruzioni se il router è occupato.
- 📦 **Un solo installer per tutto.** MicMate, il collegamento USB e il driver del microfono virtuale, in un colpo.
- 📲 **Si installa da solo sul telefono.** Il PC installa l'app Android attraverso il cavo e la apre per te.
- 🌙 **Funziona a schermo spento.** Blocca il telefono, appoggialo e continua a parlare.
- 🔁 **Si ricollega da solo.** Stacca il cavo, riattaccalo e sei di nuovo in voce.
- 🎙️ **Muto da entrambi i lati.** Clicca il microfono sul PC, o toccalo sul telefono.
- 🎚️ **Volume fino al 300%**, per le voci basse e i telefoni lontani.
- 🎨 **Material You.** L'app sul telefono prende i colori dal tuo sfondo, e quella sul PC si abbina al telefono.
- 🌍 **Italiano e inglese**, da cambiare quando vuoi in entrambe le app.
- 🔒 **Privato.** L'app Android non ha il permesso di usare internet: la tua voce può uscire solo dal cavo.

## 🚀 Installazione

1. Scarica **MicMateSetup.exe** dalla [pagina delle versioni](https://github.com/andreche42/MicMate/releases), aprilo e premi **Installa**.<br>
   MicMate non è firmato con un certificato a pagamento, quindi Windows può dire che non lo riconosce. Scegli **Ulteriori informazioni**, poi **Esegui comunque**.
2. Sul telefono attiva il **Debug USB**. Si fa una volta sola:
   - in **Impostazioni › Info sul telefono** tocca 7 volte **Numero build**;
   - cerca **Debug USB** nelle Impostazioni e attivalo.
3. Collega il telefono al PC. Quando lo chiede, spunta **Consenti sempre** e tocca **Consenti**.
4. MicMate si installa e si apre da solo sul telefono. Consenti il microfono e sei in voce.
5. In Discord, o nelle impostazioni audio del gioco, scegli **CABLE Output** come microfono.

Da lì in poi basta aprire MicMate sul PC e collegare il cavo.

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
| L'audio si ferma a schermo spento | Apri MicMate sul telefono e tocca **Escludi MicMate** nel riquadro della batteria. |
| Discord non mostra CABLE Output | Riavvia il PC una volta, poi riavvia Discord. |

## 🧠 Come funziona

```mermaid
flowchart LR
    A["📱 Microfono del telefono"] -->|cavo USB| B["💻 MicMate per Windows"]
    B --> C["🔊 CABLE Input"]
    C --> D["🎙️ CABLE Output"]
    D --> E["Discord, giochi, tutto"]
```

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
