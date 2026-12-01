# QnosCleaner

**<span style="color:#38bdf8">Könnyűsúlyú, modern megjelenésű Windows lemeztisztító és fejlesztői cache-takarító.</span>**

![Windows](https://img.shields.io/badge/OS-Windows_10_%2F_11-0078D4?style=for-the-badge)
![.NET 8](https://img.shields.io/badge/.NET-8.0_WinForms-512BD4?style=for-the-badge)
![C#](https://img.shields.io/badge/Nyelv-C%23-239120?style=for-the-badge)
![Theme](https://img.shields.io/badge/T%C3%A9ma-Light_%2F_Dark-334155?style=for-the-badge)

---

## Törölhető elemek

### 1. Rendszer, grafika és alkalmazások

| Kategória | Elem | Érintett hely / művelet | Megjegyzés | Jogosultság |
| :--- | :--- | :--- | :--- | :---: |
| **Rendszer** | **Lomtár** | Összes meghajtó Lomtára (`SHEmptyRecycleBin`) | Véglegesen üríti a Lomtárat | <span style="color:#22c55e">Felhasználói</span> |
| **Rendszer** | **Felhasználói Temp** | `%LOCALAPPDATA%\Temp` | A használatban lévő fájlokat kihagyja | <span style="color:#22c55e">Felhasználói</span> |
| **Rendszer** | **Windows Temp** | `C:\Windows\Temp` | Rendszerszintű ideiglenes fájlok | <span style="color:#f59e0b">**Admin**</span> |
| **Rendszer** | **Összeomlási memóriaképek** | `%LOCALAPPDATA%\CrashDumps` | Alkalmazás-összeomlási dumpok | <span style="color:#22c55e">Felhasználói</span> |
| **Grafika** | **Shader gyorsítótárak** | `NVIDIA\DXCache`, `NVIDIA\GLCache`, `D3DSCache` | Játékindításkor automatikusan újraépül | <span style="color:#22c55e">Felhasználói</span> |
| **Driverek** | **NVIDIA driver letöltések** | `C:\ProgramData\NVIDIA Corporation\Downloader` | Régi telepítőcsomagok | <span style="color:#f59e0b">**Admin**</span> |
| **Szerkesztők** | **VS Code / Cursor cache** | `Code` és `Cursor` (`Cache`, `CachedData`) | Beállítások és bővítmények megmaradnak | <span style="color:#22c55e">Felhasználói</span> |
| **Videó** | **CapCut gyorsítótár** | `%LOCALAPPDATA%\CapCut\User Data\Cache` | Előnézeti/proxy fájlok (projektek maradnak) | <span style="color:#22c55e">Felhasználói</span> |

### 2. Böngésző gyorsítótárak

> [!NOTE]
> A jelszavak, könyvjelzők, előzmények, sütik és aktív munkamenetek **érintetlenek maradnak**. Tisztítás előtt érdemes bezárni a böngészőt.

| Böngésző | Törölt almappák | Érintett profilok |
| :--- | :--- | :--- |
| **Google Chrome** | `Cache`, `Code Cache`, `GPUCache` | `Default` és `Profile *` |
| **Microsoft Edge** | `Cache`, `Code Cache`, `GPUCache` | `Default` és `Profile *` |
| **Brave Browser** | `Cache`, `Code Cache`, `GPUCache` | `Default` és `Profile *` |
| **Mozilla Firefox** | `cache2` | Összes profil (`Profiles\*`) |

### 3. Fejlesztői csomagkezelők és `node_modules`

| Eszköz | Futtatott parancs / művelet | Mit csinál? |
| :--- | :--- | :--- |
| **npm** | `npm cache clean --force` | Törli az `%LOCALAPPDATA%\npm-cache` tartalmát |
| **pnpm** | `pnpm store prune` | Eltávolítja a hivatkozás nélküli csomagokat a store-ból |
| **Yarn** | `yarn cache clean` | Kiüríti a globális Yarn cache-t |
| **pip** | `pip cache purge` | Törli a Python `pip` letöltési gyorsítótárát |
| **NuGet** | `dotnet nuget locals all --clear` | Kiüríti az összes helyi NuGet cache-t |
| **`node_modules` kereső** | Külön ablakos kereső és törlő | Megkeresi és méret szerint listázza a `node_modules` mappákat egy választott gyökér alatt |

---

## Funkciók

| Funkció | Leírás |
| :--- | :--- |
| <span style="color:#38bdf8">**Meghajtó-áttekintő**</span> | Valós időben mutatja a `C:` meghajtó szabad helyét és a kijelölt tételekkel felszabadítható területet. |
| <span style="color:#f59e0b">**Rendszergazda mód**</span> | Gombnyomásra újraindul emelt jogosultsággal az `ADMIN` jelvényű elemekhez. |
| <span style="color:#a78bfa">**Világos / Sötét téma**</span> | Követi a rendszer témáját, vagy kézzel váltható az oldalsávon. |
| <span style="color:#22c55e">**Naplózás**</span> | Élő naplópanel az ablak alján, valamint fájlba mentés (`%APPDATA%\QnosCleaner\log.txt`). |
| <span style="color:#94a3b8">**Lemezkarbantartó**</span> | Gyorsindító a beépített Windows `cleanmgr.exe` eszköz megnyitásához. |

---

## Biztonsági védelem

> [!IMPORTANT]
> A program több rétegű védelemmel akadályozza meg a rendszerfájlok és személyes adatok véletlen törlését.

```diff
+ Használatban lévő fájlok: automatikusan kihagyva (nem áll meg hibával)
+ Symlink / Junction védelem: a ReparsePoint attribútumú elemeket átugorja
- Tiltott útvonalak: meghajtógyökerek, Windows, System32, UserProfile, AppData gyökér
```

---

## Fordítás és futtatás

```powershell
# Fordítás és indítás
dotnet run --project QnosCleaner
```

**Követelmény:** Windows + .NET 8 SDK (`net8.0-windows`). A beállítások a `%APPDATA%\QnosCleaner\settings.json` fájlban tárolódnak.
