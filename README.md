# AnyFormat

Lehký multiplatformní konvertor videa, zvuku a obrázků. Nativně vypadající desktopová
aplikace bez reklam a bloatwaru – náhrada za Format Factory, která zvládá i dávkové
zpracování hudby v duchu **dBpoweramp**.

---

## Architektura

| Vrstva | Technologie |
| --- | --- |
| Backend | C# / .NET 8 – práce se soubory, procesy a frontou převodů |
| Rozhraní | HTML + CSS + JavaScript v systémovém WebView (WebView2 na Windows, WebKit na macOS a Linuxu) |
| Okno | [Photino.NET](https://www.tryphotino.io/) – nativní okno bez přibaleného Chromia |
| Engine | FFmpeg + ffprobe |

Výsledná binárka má řádově stovky kilobajtů a spotřeba paměti je zlomkem Electronu.
Rozhraní se vzhledem přizpůsobuje systému – Fluent na Windows 11, Aqua na macOS,
Adwaita na Linuxu – včetně světlého a tmavého režimu.

---

## Co aplikace umí

### Převody

* **Video:** MP4 (H.264), MKV, WebM (VP9), MOV, AVI, animovaný GIF s dvouprůchodovou paletou.
* **Zvuk:** MP3, FLAC, WAV, M4A, AAC, Opus, OGG.
* **Obrázky:** PNG, JPG, WebP, BMP, ICO (256×256 se zachovaným poměrem stran).
* **Extrakce zvuku z videa** – stačí u videa zvolit zvukový cílový formát.
* **Snímek z videa** – u videa zvolte obrázkový formát a uloží se první snímek.
* Nesmyslné kombinace (obrázek → MP3) aplikace odmítne ještě před spuštěním enginu.

### Funkce ve stylu dBpoweramp

* **Vícejádrové dávkové zpracování** – volitelně až 8 souborů současně.
* **Přenos a editace tagů** – interpret, album, skladba, rok, žánr… Dialog *Tagy* (klávesa `F2`)
  umí upravit i více vybraných souborů najednou.
* **Přenos obalu alba** u MP3, M4A a FLAC.
* **Schéma pojmenování** se zástupnými značkami – z hromady souborů vznikne rovnou
  utříděná knihovna:
  `[artist]`, `[albumartist]`, `[album]`, `[title]`, `[track]`, `[disc]`, `[year]`, `[genre]`, `[filename]`, `[format]`.
  Například `[artist]/[year] [album]/[track] [title]` vytvoří i odpovídající podsložky.
* **DSP:** vyrovnání hlasitosti podle EBU R128 (−14 až −23 LUFS), převzorkování,
  změna bitové hloubky (16/24 bitů), převod na mono či stereo.
* **Nastavení kodeku:** VBR i CBR pro ztrátové formáty, úroveň komprese FLAC 0–8.
* **Vlastnosti souborů** – ffprobe přečte délku, rozlišení, kodek, vzorkování,
  bitovou hloubku a datový tok; dvojklik na řádek zobrazí vše v detailu.
* **Přidání celé složky** včetně podsložek.

Co naopak **není** součástí: ripování CD a AccurateRip – k tomu je potřeba přístup
k mechanice a databázi, což je mimo záběr tohoto nástroje.

### Příprava enginu

Chybí-li FFmpeg v systému, aplikace jej sama stáhne do `%LOCALAPPDATA%\AnyFormat\tools`
(pevná verze, stažený balíček se ověřuje proti otisku SHA-256). Přenosná varianta může mít
engine přibalený i v podsložce `tools/` vedle aplikace. Mezitím lze
normálně přidávat soubory a nastavovat převod; stisknutím *Převést* se dávka spustí
automaticky hned po dokončení přípravy. V dialogu *Engine FFmpeg* (kliknutím na stav
v panelu nástrojů) lze také zadat cestu k vlastní binárce.

---

## Klávesové zkratky

| Zkratka | Akce |
| --- | --- |
| `Ctrl`/`Cmd` + `O` | Přidat soubory |
| `Ctrl`/`Cmd` + `Shift` + `O` | Přidat složku |
| `Ctrl`/`Cmd` + `Enter` | Spustit převod |
| `Ctrl`/`Cmd` + `A` | Vybrat vše |
| `Delete` | Odebrat vybrané z fronty |
| `F2` | Upravit tagy vybraných souborů |
| `Esc` | Zastavit probíhající převod |
| Šipky nahoru/dolů | Pohyb ve frontě |

---

## Spuštění ve vývoji

```bash
dotnet run
```

## Sestavení spustitelného souboru

Závislé na .NET 8 (nejmenší velikost):

```bash
dotnet publish -c Release -r win-x64 --self-contained false -o ./publish
```

Samostatný balíček bez nutnosti instalovat .NET:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish-standalone
```

## Vydání přes GitHub Actions

Workflow [`.github/workflows/release.yml`](.github/workflows/release.yml) sestaví balíčky pro
Windows x64, Linux x64 a macOS (Apple Silicon i Intel) a vytvoří GitHub Release.

```bash
git tag v1.1.0
git push origin v1.1.0
```

Totéž lze spustit ručně v záložce **Actions → Release AnyFormat → Run workflow**.

---

## Struktura projektu

```
Program.cs                      Start aplikace a konfigurace okna
Ipc/IpcBridge.cs                Serializace zpráv mezi C# a JavaScriptem
Ipc/AppController.cs            Obsluha akcí z rozhraní
Models/                         Datové třídy sdílené s rozhraním
Services/FFmpegManager.cs       Hledání, ověření a automatické stažení enginu
Services/MediaProbe.cs          Čtení vlastností a tagů přes ffprobe
Services/FFmpegArguments.cs     Sestavení argumentů převodu
Services/ConversionService.cs   Spuštění FFmpeg a čtení průběhu
Services/ConversionQueue.cs     Souběžné zpracování celé dávky
Services/OutputNaming.cs        Schéma pojmenování a kolize názvů
Services/FileCollector.cs       Procházení složek a tvorba položek fronty
wwwroot/css/                    Motiv podle platformy, ovládací prvky, rozvržení
wwwroot/js/                     Most na backend, fronta, inspektor a propojení UI
```
