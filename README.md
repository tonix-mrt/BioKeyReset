# BioKey Reset

Windows-Desktop-App (**C# / WPF, .NET 8, x64**, ohne externe NuGet-Abhängigkeiten) zur Diagnose, Verwaltung und zum sicheren Flash-Reset des **Kensington VeriMark IT Fingerprint Key** (`USB\VID_047D&PID_8054`, Treiberpaket `kensington-123`).

## Features
- **Fluent Dual Design**: Moderne Windows-11-Seitenleiste kombiniert mit klaren Einstellungs-Zeilen
- **Theme-Umschalter**: Live-Wechsel zwischen **Hell**, **Dunkel** und **System** (dauerhaft gespeichert in `%LocalAppData%\BioKeyReset\settings.json`)
- **Dynamische Versionierung**: App-Version wird automatisch aus dem GitHub-Release-Tag übernommen
- **Geräte- & Flash-Diagnose**: Reale Belegung aller Templates im Stick-Flash (`0x0044202C`) inkl. verwaister Einträge
- **Windows Hello Verwaltung**: Registrierte Finger auflisten, einzeln löschen, Sensor testen (`WinBioIdentify`)
- **Sicherer Datenbank-Reset**: Kompletter Flash-Reset über `OnEraseDatabase` (`0x00442028`) inkl. automatischem Readback & `WbioSrvc`-Steuerung
- **Soft-Reset & Experten-Bereich**: Sensor-Neustart (`0x00440008`) sowie doppelt gesicherter Ownership-Reset (`0x00442040`)
- **Diagnose-Protokoll**: Live-Ausgabe aller IOCTL-HEX-Antworten mit Kopieren & Leeren

## Download & Starten
- Lade die aktuelle Version (`BioKeyReset-v*-win-x64.zip`) unter **[Releases](https://github.com/tonix-mrt/BioKeyReset/releases/latest)** herunter.
- Entpacke das Archiv und starte `BioKeyReset.exe` (fordert automatisch Administratorrechte per UAC an, da der Treiber direkten Zugriff nur für Administratoren erlaubt).

## Offizieller Treiber-Download (Hersteller)
- [Kensington VeriMark Setup & Treiber-Download](https://www.kensington.com/software/verimark-setup/) — offizielles Portal von Kensington für die **VeriMark IT Fingerprint Key**-Treiber (`USB\VID_047D&PID_8054`, Paket `kensington-123` / `v6.0.25.1123`).
- In der Regel wird der Treiber auch automatisch über Windows Update (bzw. *Optionale Updates → Synaptics Incorporated – Biometric*) installiert.

## Build, Versionsverwaltung & Sicherheit
- Alle Builds und Selbsttests laufen reproduzierbar über GitHub Actions (`windows-latest`, Node.js 24) in `.github/workflows/release.yml`.
- Neue Releases lassen sich direkt unter **Actions → Build & Release → Run workflow** per `patch`, `minor`, `major` oder `custom_version` erstellen (aktualisiert `.csproj`, Tag, Build, ZIP und `SHA256SUMS.txt` automatisch).
- Die Workflow-Datei ist bereits für die kostenlose Code-Signierung über die **SignPath Foundation** vorbereitet.

## Lizenz
Dieses Projekt steht unter der [MIT-Lizenz](LICENSE).

## Marken- & Haftungshinweis
**BioKey Reset** ist ein unabhängiges Open-Source-Projekt und steht in **keiner Verbindung** zu Kensington, ACCO Brands oder Synaptics und wird von diesen weder unterstützt noch gesponsert. Alle genannten Markennamen (z. B. *Kensington*, *VeriMark*, *Synaptics*) gehören ihren jeweiligen Rechteinhabern und werden ausschließlich zur Beschreibung der Hardware-Kompatibilität (`USB\VID_047D&PID_8054`) genannt.
