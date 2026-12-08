# Virtual Pet for Windows 11


[![.NET 10](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

A modern project built in **C# / WPF (.NET 10)** that revives and enhances classic desktop virtual assistants—such as those from Microsoft Agent and BonziBUDDY (**Clippy, Bonzi, Merlin, Peedy, Rover, Genie, Links, Rocky, F1, and Genius**)—making them genuinely useful for today’s Windows environment.


---

## Key Features

- **All 10 classic characters:** Includes a multi-layer engine (`overlayCount`), branching logic, idle animations, and `.mp3` sound effects.
- **Startup habit tracking:** Learns which applications you use when starting Windows and suggests opening them with a single click via the speech bubble (you can pin favorites or ignore apps you don’t want).
- **Music control and integration:** Search for and play music on **Spotify**, **Apple Music**, and **YouTube Music**. Features a live "Now Playing" bar via the Windows Media Session API (`⏮`, `⏯`, `⏭`) and suggests music based on your schedule and work rhythm.
- **Ready-to-use AI brain:** Works out of the box—no API keys required (*free to use*)—featuring conversation memory, quick mathematical calculations, and integration with Wikipedia/DuckDuckGo. Also includes presets for **local Ollama**, **Google Gemini**, **Groq**, and **OpenAI**, accessible under *Settings → Voice & AI*. - **Unique voice for each pet:** Each of the 10 characters comes with a distinct default voice, rhythm, and tone (utilizing Windows 11 OneCore local voices, Google TTS, and classic SAPI). You can customize each pet individually or apply a global voice setting.
- **5 retro dialog window styles:** Switch on the fly between **Office 97**, **Windows 98/2000**, **Windows XP Luna**, **Retro Y2K Purple**, and **Retro CRT Terminal**.
- **Live countdown timers:** Supports natural language input (e.g., *"set a 3-minute timer,"* *"remind me in 45 seconds,"* or *"pomodoro"*); includes a quick-access panel and a live status bar.
- **Smart Windows 11 app launching:** Easily locate and launch modern apps from `shell:AppsFolder` (such as Steam, Discord, WhatsApp, Apple Music, VS Code, Calculator, etc.), the Start Menu, your desktop, or the Windows Registry.
- **"Always on top" with user-friendly behavior:** Use the **`📌`** button to keep the pet on top of other windows; it will automatically hide when you are playing games or watching videos in full-screen mode.

---


---

## Installation and Usage

### Option A: Direct Download (GitHub Releases)
1. Download the `.zip` file from the **Releases** tab.
2. Extract the contents to a folder and run `MascotaVirtual.exe`.
3. Upon the first launch, the app will ask if you would like to automatically download the 10 classic characters (you can also run `scripts/download-characters.ps1` manually).

### Option B: Build from Source Code
Requirements: Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). ```powershell
# 1. Download the 10 classic characters locally
powershell -ExecutionPolicy Bypass -File scripts/download-characters.ps1

# 2. Build and run
dotnet run --project src/MascotaVirtual -c Release

# 3. (Optional) Create direct launchers (.bat files and .lnk shortcuts)
powershell -ExecutionPolicy Bypass -File scripts/create-launchers.ps1
```

### Automated tests

```powershell
dotnet test MascotaVirtual.sln -c Release
```

---

## Legal Notice / Disclaimer

This repository contains **only the source code for the modern engine, the interface, and the local download scripts**, licensed under the MIT License.

- The classic sprites, animations, and sound effects for characters such as **Clippy, Merlin, Peedy, Rover, Genie, Links, Rocky, F1, Genius**, and **Bonzi** belong to their respective copyright holders (Microsoft Corporation / Bonzi Software) and **are neither distributed nor hosted in this repository**.
- The `scripts/download-characters.ps1` script downloads these assets solely to the user's local machine from public preservation repositories (e.g., `smore-inc/clippy.js`); alternatively, users may import their own custom character packs.
- This is an independent, non-profit project with no official affiliation with Microsoft or Bonzi Software.

---

## Credits

Created by **Pedro Pablo**
📸 Instagram: [@ciantastico](https://www.instagram.com/ciantastico/)
# Mascota Virtual para Windows 11


[![.NET 10](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Un proyecto moderno en **C# / WPF (.NET 10)** que rescata y mejora a los clásicos asistentes virtuales de escritorio de Microsoft Agent y BonziBUDDY (**Clippy, Bonzi, Merlin, Peedy, Rover, Genie, Links, Rocky, F1 y Genius**) para hacerlos realmente útiles en el Windows actual.


---

## Funcionalidades principales

- **Los 10 personajes clásicos completos:** motor multi-capa (`overlayCount`), ramificaciones, animaciones *idle* y efectos de sonido `.mp3`.
- **Aprendizaje de hábitos al encender el PC:** recuerda qué aplicaciones usas al iniciar Windows y te sugiere abrirlas con un clic desde el globo de diálogo (puedes fijar favoritas o ignorar las que no quieras).
- **Control e integración musical:** busca y reproduce en **Spotify**, **Apple Music** y **YouTube Music**, muestra una barra *Now Playing* en vivo vía Windows Media Session (`⏮`, `⏯`, `⏭`) y sugiere música según tus horarios y ritmo de trabajo.
- **Cerebro de IA listo para usar:** funciona de inmediato sin claves API (*Gratis sin clave*), con memoria de conversación, cálculo matemático rápido y respaldo de Wikipedia/DuckDuckGo. También incluye presets para **Ollama local**, **Google Gemini**, **Groq** y **OpenAI** en *Configuración → Voz e IA*.
- **Voz propia para cada mascota:** cada uno de los 10 personajes tiene una voz, ritmo y tono únicos por defecto (usando voces locales de Windows 11 OneCore, Google TTS y SAPI clásico), con opción de personalizar cada mascota por separado o usar una voz global.
- **5 estilos retro de ventana de diálogo:** cambia en vivo entre **Office 97**, **Windows 98/2000**, **Windows XP Luna**, **Retro Y2K Morado** y **Terminal Retro CRT**.
- **Temporizadores con cuenta regresiva en vivo:** entiende lenguaje natural (*"pon un temporizador de 3 minutos"*, *"en 45 segundos avísame"*, *"pomodoro"*) e incluye panel rápido y barra en vivo.
- **Apertura inteligente de apps de Windows 11:** encuentra apps modernas de `shell:AppsFolder` (Steam, Discord, WhatsApp, Apple Music, VS Code, Calculadora, etc.), Menú Inicio, Escritorio y Registro.
- **Siempre encima con respeto al usuario:** botón **`📌`** para superponer o desactivar sobre otras ventanas, ocultándose automáticamente en juegos o videos a pantalla completa.

---


---

## Instalación y uso

### Opción A: Descarga directa (GitHub Releases)
1. Descarga el archivo `.zip` desde la pestaña **Releases**.
2. Descomprímelo en una carpeta y abre `MascotaVirtual.exe`.
3. En la primera ejecución la app te preguntará si deseas descargar automáticamente los 10 personajes clásicos (también puedes ejecutar `scripts/download-characters.ps1` manualmente).

### Opción B: Compilar desde el código fuente
Requisitos: Windows 10/11 y [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
# 1. Descargar localmente los 10 personajes clásicos
powershell -ExecutionPolicy Bypass -File scripts/download-characters.ps1

# 2. Compilar y ejecutar
dotnet run --project src/MascotaVirtual -c Release

# 3. (Opcional) Crear lanzadores directos (.bat y acceso directo .lnk)
powershell -ExecutionPolicy Bypass -File scripts/create-launchers.ps1
```

### Pruebas automatizadas

```powershell
dotnet test MascotaVirtual.sln -c Release
```

---

## Aviso legal / Disclaimer

Este repositorio contiene **únicamente el código fuente del motor moderno, la interfaz y los scripts de descarga local** bajo licencia MIT.

- Los sprites, animaciones y efectos de sonido clásicos de personajes como **Clippy, Merlin, Peedy, Rover, Genie, Links, Rocky, F1, Genius** y **Bonzi** pertenecen a sus respectivos propietarios de derechos de autor (Microsoft Corporation / Bonzi Software) y **no se distribuyen ni alojan en este repositorio**.
- El script `scripts/download-characters.ps1` descarga dichos recursos únicamente de forma local en el equipo del usuario desde repositorios públicos de preservación (`smore-inc/clippy.js`), o bien el usuario puede importar sus propios packs de personajes personalizados.
- Proyecto independiente sin fines de lucro ni afiliación oficial con Microsoft ni Bonzi Software.

---

## Créditos

Hecho por **Pedro Pablo**  
📸 Instagram: [@ciantastico](https://www.instagram.com/ciantastico/)
