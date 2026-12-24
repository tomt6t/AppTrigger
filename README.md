# AppTrigger (Windows 11)

Jednoduchá a extrémně nenáročná aplikace pro Windows 11, která automaticky spustí vybrané doprovodné programy (a volitelně přepne **DisplayMagician / NVIDIA Surround** profil) ve chvíli, kdy se spustí zadaná hlavní (trigger) aplikace.

## Vlastnosti
- **Minimální náročnost na systém:** Používá nativní Win32 `CreateToolhelp32Snapshot` (bez WMI a bez potřeby práv správce). Při běhu v oznamovací oblasti (tray) má téměř 0 % zátěž CPU a jen několik MB RAM.
- **Žádné závislosti:** Samostatný `AppTrigger.exe` (~58 KB) zkompilovaný přímo pro .NET Framework 4.8 (součást Windows 11).
- **Přepínání DisplayMagician / NVIDIA Surround profilů:**
  - Automatická detekce `DisplayMagicianConsole.exe` a načtení uložených profilů (`AllProfiles -p`).
  - Aktivace zvoleného profilu při startu trigger aplikace (např. `Surround` nebo `Surround + small`).
  - Volitelný návrat na předchozí nebo konkrétní profil po ukončení trigger aplikace (např. `Independent monitors`).
  - Volitelná pauza po přepnutí před spuštěním doprovodných aplikací (aby se rozlišení/Surround stihl usadit).
- **Plně manuální pravidla:**
  - Výběr trigger aplikace tlačítkem **Procházet…**, přímým zadáním názvu procesu (např. `eurotrucks2.exe`) nebo výběrem z právě běžících procesů (**Běžící…**).
  - K jednomu triggeru lze přidat libovolný počet doprovodných aplikací (`.exe`, `.lnk`, `.bat`, `.cmd`).
  - U každé doprovodné aplikace lze nastavit zpoždění spuštění, argumenty, pracovní složku, **Nespouštět, pokud už běží**, **Spustit minimalizovaně** a **Zavřít po ukončení trigger aplikace** (zavře jen proces, který AppTrigger sám spustil).
- **Chytré ukládání konfigurace:**
  - Pokud je složka vedle `AppTrigger.exe` zapisovatelná, ukládá se `config.json` přímo do ní (portable režim).
  - Pokud je aplikace např. v `Program Files`, automaticky se `config.json` ukládá do `%APPDATA%\AppTrigger\config.json` bez potřeby práv správce.
- **Provoz v oznamovací oblasti (tray):**
  - Zavření okna (`×`) skryje aplikaci u hodin; úplné ukončení je přes pravé tlačítko na ikoně → **Ukončit**.
  - Volitelné **Spouštět s Windows** (přes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`) a **Spustit skryté v tray**.

## Příklad použití
1. Klikněte na **+ Nové pravidlo** → pojmenujte např. `ETS2`.
2. Jako **Trigger aplikaci** vyberte `eurotrucks2.exe`.
3. V sekci **Displej / DisplayMagician** volitelně vyberte profil při startu (např. `Surround`) a po ukončení (např. `vrátit předchozí profil` nebo `Independent monitors`).
4. Přidejte doprovodné aplikace (např. `Resize Raccoon` a `RS.SCSTelemetryApp`).
5. Stejně vytvořte pravidlo např. pro `LMU` (`Le Mans Ultimate.exe`) a přiřaďte `CrewChief`.
6. Volitelně zapněte **Spouštět s Windows** a **Spustit skryté v tray**.

## Sestavení ze zdrojových kódů
Stačí vestavěný kompilátor .NET Framework 4.8 ve Windows 11:
```powershell
.\build.ps1
```

## Stažení
Hotový spustitelný soubor `AppTrigger.exe` najdete v sekci **Releases**.
