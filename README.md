# QnosCleaner

Könnyűsúlyú, modern megjelenésű Windows lemeztisztító (.NET 8 / WinForms).

## Mit takarít?

- **Rendszer és Temp:** Lomtár (összes meghajtó), Felhasználói Temp, Windows Temp *(admin)*, összeomlási memóriaképek (`CrashDumps`)
- **Grafika és driverek:** NVIDIA `DXCache` / `GLCache`, DirectX `D3DSCache`, régi NVIDIA driver letöltések *(admin)*
- **Böngészők:** Chrome, Edge, Brave és Firefox gyorsítótár *(jelszavak, könyvjelzők és munkamenetek érintetlenek)*
- **Alkalmazások:** VS Code és Cursor (`Cache`, `CachedData`), CapCut gyorsítótár
- **Fejlesztői cache-ek:** `npm`, `pnpm`, `yarn`, `pip`, `dotnet nuget`

## További funkciók

- **`node_modules` kereső:** Külön ablakban felkutatja és méret szerint listázza a `node_modules` mappákat egy megadott gyökérmappa alatt, majd törli a kijelölteket.
- **Heti ütemezés:** Egy kattintással beállítható vasárnap 12:00-ra a Windows Feladatütemezőben (`--auto` csendes módban fut).
- **Rendszergazda mód:** Opcionális újraindítás adminisztrátori jogokkal a rendszerszintű mappákhoz.
- **Téma és naplózás:** Világos / sötét téma, beállítások mentése és naplófájl (`%APPDATA%\QnosCleaner\`).
- **Lemezkarbantartó:** Gyorsindító a beépített Windows `cleanmgr.exe` eszközhöz.

## Biztonság

- A használatban lévő fájlokat kihagyja.
- Nem követi a symlinkeket és junctionöket (`ReparsePoint`).
- Védelmet nyújt a meghajtó- és rendszer-gyökérmappák véletlen törlése ellen.

## Futtatás / Fordítás

- **Követelmény:** Windows, .NET 8 SDK (`net8.0-windows`)
- **Fordítás:** `dotnet build` vagy `dotnet run --project QnosCleaner`
- **Csendes mód:** `QnosCleaner.exe --auto`
