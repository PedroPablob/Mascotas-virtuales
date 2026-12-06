# Mascota Virtual para Windows 11

[![.NET 10](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Un proyecto moderno en **C# / WPF (.NET 10)** que rescata y mejora a los clásicos asistentes virtuales de escritorio de Microsoft Agent y BonziBUDDY (**Clippy, Bonzi, Merlin, Peedy, Rover, Genie, Links, Rocky, F1 y Genius**) para hacerlos realmente útiles en el Windows actual.

> **100 % limpio, open-source y libre de adware.**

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

## Las 10 mascotas y sus voces por defecto

| Personaje | Voz por defecto | Personalidad vocal |
| :--- | :--- | :--- |
| **Clippy** | Microsoft Laura (rápida, tono `+10`) | Ágil, clara y amigable estilo asistente de oficina |
| **Bonzi** | Microsoft Pablo (pausada, tono `-22`) | Grave, profunda y bromista de gorila carismático |
| **Merlin** | Microsoft Pablo (lenta, tono `-15`) | Masculina pausada y solemne de mago sabio |
| **Peedy** | Microsoft Laura (rápida, tono `+24`) | Aguda, rápida y chispeante como un loro parlanchín |
| **Rover** | Microsoft Pablo (rápida, tono `+16`) | Juvenil, brillante y energética de perrito explorador |
| **Genie** | Google Español México (ritmo `+1`, tono `-6`) | Acento latino expresivo y teatral de genio ingenioso |
| **Links** | Microsoft Helena (calmada, tono `+8`) | Femenina serena, elegante y curiosa de gato atento |
| **Rocky** | Microsoft Pablo (dinámica, tono `-8`) | Firme, enérgica y optimista de perro leal |
| **F1** | Microsoft Helena SAPI Clásico (ritmo `+2`, tono `+6`) | Timbre sintético retro perfecto para un robot |
| **Genius** | Google Español España (pausada, tono `-10`) | Articulada, clara y académica de científico |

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

Hecho por **@ciantastico**  
📸 Instagram: [@ciantastico](https://www.instagram.com/ciantastico/)
