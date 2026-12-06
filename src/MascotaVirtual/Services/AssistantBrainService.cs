using System.Data;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MascotaVirtual.Models;

namespace MascotaVirtual.Services;

public enum BrainCardType
{
    None,
    QuickActions,
    StartupSuggestions,
    MusicPanel,
    TimerPanel,
    CharacterPicker
}

public sealed record AiPresetInfo(
    string DisplayName,
    string Endpoint,
    string DefaultModel,
    bool RequiresApiKey,
    string HelpNote);

internal sealed record LlmQueryResult(
    bool Success,
    string? Content,
    string? ErrorReason = null,
    int? StatusCode = null,
    bool MissingApiKey = false);

public sealed class AssistantResponse
{
    public required string ReplyText { get; init; }
    public SemanticAnimation Animation { get; init; } = SemanticAnimation.Explain;
    public BrainCardType CardToShow { get; init; } = BrainCardType.None;
    public string? SwitchCharacterName { get; init; }
    public TimeSpan? StartTimerDuration { get; init; }
    public string? TimerLabel { get; init; }
    public bool CancelActiveTimer { get; init; }
    public bool? SetAlwaysOnTop { get; init; }
    public bool SpeakReply { get; init; } = true;
}

public sealed class AssistantBrainService
{
    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static readonly string[] BuiltInSpanishJokes =
    [
        "¿Por qué el libro de matemáticas estaba tan triste? Porque tenía demasiados problemas.",
        "¿Qué le dice un bit a otro bit? Nos vemos en el bus.",
        "¿Por qué los programadores confunden Halloween con Navidad? Porque Oct 31 es igual a Dec 25.",
        "—Doctor, tengo un problema: nadie me hace caso. —¡Que pase el siguiente!",
        "¿Qué hace una computadora cuando tiene frío? Cierra todas sus Windows.",
        "¿Cuál es el colmo de un clip asistente? Perder la hoja en blanco.",
        "Un usuario llama a soporte: 'Mi PC dice presione cualquier tecla, pero no encuentro la tecla Cualquiera'.",
        "¿Por qué el servidor fue a terapia? Porque tenía demasiadas peticiones sin resolver.",
        "¿Qué le dice una impresora a otra? ¿Esa hoja es tuya o es impresión mía?",
        "Había una vez un chiste de UDP... pero no sé si te llegó."
    ];

    private readonly SettingsService _settings;
    private readonly CharacterRepository _characters;
    private readonly SystemHelperService _systemHelper;
    private readonly HabitTrackerService _habits;
    private readonly MusicService _music;

    private readonly List<(string Role, string Content)> _history = [];
    private int _jokeIndex;
    private int _factIndex;

    private static readonly string[] BuiltInFunFacts =
    [
        "¿Sabías que los pulpos tienen tres corazones y sangre azul? Dos bombean sangre a las branquias y el tercero al resto del cuerpo.",
        "¿Sabías que en Venus un día dura más que un año? Tarda más en girar sobre su propio eje (243 días terrestres) que en rodear al Sol (225 días).",
        "¿Sabías que la miel natural nunca se echa a perder? Se han encontrado tarros de miel de hace más de 3.000 años en tumbas egipcias que siguen siendo comestibles.",
        "¿Sabías que el primer 'bug' informático real fue una polilla? En 1947 Grace Hopper encontró una polilla atrapada en un relé de la computadora Harvard Mark II.",
        "¿Sabías que los tiburones son más antiguos que los árboles? Existen registros fósiles de tiburones de hace más de 400 millones de años.",
        "¿Sabías que el Monte Everest sigue creciendo? Las placas tectónicas lo elevan unos 4 milímetros cada año.",
        "¿Sabías que las nutrias marinas se toman de la mano mientras duermen? Así evitan separarse por las corrientes del mar.",
        "¿Sabías que la Torre Eiffel crece hasta 15 centímetros en verano? El calor dilata la estructura de hierro pudelado."
    ];

    public AssistantBrainService(
        SettingsService settings,
        CharacterRepository characters,
        SystemHelperService systemHelper,
        HabitTrackerService habits,
        MusicService music)
    {
        _settings = settings;
        _characters = characters;
        _systemHelper = systemHelper;
        _habits = habits;
        _music = music;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "MascotaVirtual/2.0 (Windows Desktop Assistant)");
        return client;
    }

    public static AiPresetInfo GetPresetDefaults(AiProviderPreset preset) => preset switch
    {
        AiProviderPreset.GratisSinClave => new AiPresetInfo(
            "Gratis sin clave (listo para usar)",
            "https://text.pollinations.ai/openai",
            "openai-fast",
            RequiresApiKey: false,
            "Funciona de inmediato sin crear cuentas ni claves API (requiere internet)."),
        AiProviderPreset.OllamaLocal => new AiPresetInfo(
            "Ollama (IA Local en tu PC)",
            "http://localhost:11434/v1/chat/completions",
            "llama3.2",
            RequiresApiKey: false,
            "100% privado y sin internet. Requiere tener Ollama ejecutándose en tu PC."),
        AiProviderPreset.GoogleGemini => new AiPresetInfo(
            "Google Gemini (API Key gratuita)",
            "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
            "gemini-2.5-flash",
            RequiresApiKey: true,
            "Obtén una clave gratuita en aistudio.google.com/apikey y pégala abajo."),
        AiProviderPreset.Groq => new AiPresetInfo(
            "Groq (Muy rápido, API Key gratuita)",
            "https://api.groq.com/openai/v1/chat/completions",
            "llama-3.3-70b-versatile",
            RequiresApiKey: true,
            "Obtén una clave gratuita en console.groq.com/keys."),
        AiProviderPreset.OpenAI => new AiPresetInfo(
            "OpenAI (API Key)",
            "https://api.openai.com/v1/chat/completions",
            "gpt-4o-mini",
            RequiresApiKey: true,
            "Usa tu clave de platform.openai.com/api-keys."),
        _ => new AiPresetInfo(
            "Personalizado (OpenAI-compatible)",
            "http://localhost:11434/v1/chat/completions",
            "llama3.2",
            RequiresApiKey: false,
            "Cualquier servidor compatible con /v1/chat/completions (LM Studio, OpenRouter, etc.).")
    };

    public void ClearConversationHistory() => _history.Clear();

    public async Task<List<string>> DetectOllamaModelsAsync()
    {
        var models = new List<string>();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var resp = await SharedHttp.GetAsync("http://localhost:11434/api/tags", cts.Token);
            if (!resp.IsSuccessStatusCode) return models;

            var json = await resp.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("models", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.TryGetProperty("name", out var nameEl))
                    {
                        var name = nameEl.GetString();
                        if (!string.IsNullOrWhiteSpace(name)) models.Add(name);
                    }
                }
            }
        }
        catch
        {
            // Ollama not running locally.
        }
        return models;
    }

    public async Task<(bool Success, string Message)> TestLlmConnectionAsync(
        string endpoint,
        string model,
        string apiKey,
        CharacterPack pack)
    {
        var result = await QueryLlmCoreAsync(
            "Saluda brevemente en una sola frase para confirmar que la conexión funciona.",
            pack,
            endpoint,
            model,
            apiKey,
            includeHistory: false);

        return result.Success && !string.IsNullOrWhiteSpace(result.Content)
            ? (true, result.Content)
            : (false, result.ErrorReason ?? "No se recibió respuesta del proveedor de IA.");
    }

    public async Task<AssistantResponse> HandleUserInputAsync(string input, CharacterPack currentPack)
    {
        var text = input.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return new AssistantResponse
            {
                ReplyText = "¿En qué te puedo ayudar hoy? Pregúntame lo que quieras, pídeme música o revisa tus sugerencias de inicio.",
                Animation = SemanticAnimation.Suggest,
                CardToShow = BrainCardType.QuickActions
            };
        }

        var lower = text.ToLowerInvariant();

        // 1. Always-On-Top toggle commands
        if (lower.Contains("deja de estar encima") ||
            lower.Contains("quitar siempre encima") ||
            lower.Contains("desactiva siempre encima") ||
            lower.Contains("desactivar siempre encima") ||
            lower.Contains("desactiva superponer") ||
            lower.Contains("no te superpongas"))
        {
            return new AssistantResponse
            {
                ReplyText = "Entendido, desactivé el modo siempre encima. Puedes volver a fijarme con el botón 📌 cuando quieras.",
                Animation = SemanticAnimation.Pleased,
                SetAlwaysOnTop = false
            };
        }

        if (lower.Contains("siempre encima") ||
            lower.Contains("mantener encima") ||
            lower.Contains("mantente encima") ||
            lower.Contains("superponer") ||
            lower.Contains("ponte encima"))
        {
            return new AssistantResponse
            {
                ReplyText = "¡Listo! Me mantendré visible por encima de tus otras aplicaciones.",
                Animation = SemanticAnimation.Pleased,
                SetAlwaysOnTop = true
            };
        }

        // 2. Character picker & Switch character
        if (lower.Contains("cambiar mascota") ||
            lower.Contains("cambiar de mascota") ||
            lower.Contains("cambia de mascota") ||
            lower.Contains("ver mascotas") ||
            lower.Contains("elegir mascota") ||
            lower is "mascotas" or "personajes")
        {
            return new AssistantResponse
            {
                ReplyText = "Elige qué mascota quieres que te acompañe ahora:",
                Animation = SemanticAnimation.Wave,
                CardToShow = BrainCardType.CharacterPicker
            };
        }

        var switchMatch = Regex.Match(lower, @"(?:cambia(?:r)?(?:\s+a|\s+de\s+mascota\s+a)?|usa(?:r)?\s+a|llama(?:r)?\s+a)\s+([a-z0-9]+)");
        if (switchMatch.Success)
        {
            var requestedName = switchMatch.Groups[1].Value;
            var found = _characters.FindByName(requestedName);
            if (found is not null)
            {
                ClearConversationHistory();
                return new AssistantResponse
                {
                    ReplyText = $"¡Listo! Trayendo a {found.DisplayName} al escritorio.",
                    Animation = SemanticAnimation.Wave,
                    SwitchCharacterName = found.Name
                };
            }
        }

        // 2.5 Timers & Pomodoro (checked BEFORE music "pon ..." so "pon un temporizador..." never searches music)
        if (lower.Contains("cancela el temporizador") ||
            lower.Contains("cancelar temporizador") ||
            lower.Contains("detén el temporizador") ||
            lower.Contains("deten el temporizador") ||
            lower.Contains("parar temporizador") ||
            lower.Contains("quitar temporizador"))
        {
            return new AssistantResponse
            {
                ReplyText = "Temporizador cancelado.",
                Animation = SemanticAnimation.Pleased,
                CancelActiveTimer = true
            };
        }

        if (TryParseTimerCommand(text, out TimeSpan timerDuration, out string timerLabel))
        {
            string pretty = FormatDurationSpanish(timerDuration);
            return new AssistantResponse
            {
                ReplyText = timerLabel == "Pomodoro"
                    ? "¡Pomodoro de 25 minutos en marcha! Te avisaré cuando termine."
                    : $"¡Listo! Puse un temporizador de {pretty}. Te avisaré cuando termine.",
                Animation = SemanticAnimation.Write,
                StartTimerDuration = timerDuration,
                TimerLabel = timerLabel
            };
        }

        if (lower is "temporizador" or "temporizadores" or "timer" or "poner temporizador" or "pon un temporizador" or "nuevo temporizador")
        {
            return new AssistantResponse
            {
                ReplyText = "Elige un tiempo rápido o escribe la duración personalizada:",
                Animation = SemanticAnimation.Write,
                CardToShow = BrainCardType.TimerPanel
            };
        }

        // 3. Startup suggestions / habits
        if (lower.Contains("sugerencias de inicio") ||
            lower.Contains("apps de inicio") ||
            lower.Contains("que apps uso") ||
            lower.Contains("qué apps uso") ||
            lower.Contains("mis habitos") ||
            lower.Contains("mis hábitos") ||
            lower.Contains("inicio del pc"))
        {
            return new AssistantResponse
            {
                ReplyText = "Aquí tienes las aplicaciones que suelo verte usar al encender tu PC:",
                Animation = SemanticAnimation.Suggest,
                CardToShow = BrainCardType.StartupSuggestions
            };
        }

        // 4. Music playback controls
        if (lower is "pausa" or "pausar" or "pause" or "reanuda" or "reanudar" or "play" or "continuar")
        {
            await _music.TogglePlayPauseAsync();
            return new AssistantResponse
            {
                ReplyText = "Alternando reproducción de música.",
                Animation = SemanticAnimation.Music
            };
        }

        if (lower is "siguiente" or "next" || lower.Contains("siguiente canción") || lower.Contains("siguiente cancion"))
        {
            await _music.NextTrackAsync();
            return new AssistantResponse
            {
                ReplyText = "Saltando a la siguiente canción.",
                Animation = SemanticAnimation.Music
            };
        }

        if (lower is "anterior" or "previous" || lower.Contains("canción anterior") || lower.Contains("cancion anterior"))
        {
            await _music.PreviousTrackAsync();
            return new AssistantResponse
            {
                ReplyText = "Volviendo a la canción anterior.",
                Animation = SemanticAnimation.Music
            };
        }

        if (lower.Contains("sube el volumen") || lower.Contains("subir volumen"))
        {
            _music.AdjustVolume(4);
            return new AssistantResponse
            {
                ReplyText = "Subiendo el volumen.",
                Animation = SemanticAnimation.Pleased
            };
        }

        if (lower.Contains("baja el volumen") || lower.Contains("bajar volumen"))
        {
            _music.AdjustVolume(-4);
            return new AssistantResponse
            {
                ReplyText = "Bajando el volumen.",
                Animation = SemanticAnimation.Pleased
            };
        }

        if (lower.Contains("silencia") || lower.Equals("mute"))
        {
            _music.ToggleMute();
            return new AssistantResponse
            {
                ReplyText = "Alternando silencio del sistema.",
                Animation = SemanticAnimation.Explain
            };
        }

        if (lower.Contains("qué está sonando") || lower.Contains("que esta sonando") || lower.Contains("now playing"))
        {
            var np = await _music.GetNowPlayingAsync();
            var reply = np is null
                ? "No detecto música reproduciéndose ahora mismo. ¿Quieres que pongamos algo?"
                : $"Ahora suena: {np.DisplayText} (en {np.SourceApp}).";
            return new AssistantResponse
            {
                ReplyText = reply,
                Animation = SemanticAnimation.Music,
                CardToShow = np is null ? BrainCardType.MusicPanel : BrainCardType.None
            };
        }

        if (lower.Contains("sugiere musica") || lower.Contains("sugiere música") ||
            lower.Contains("poner musica") || lower.Contains("poner música") ||
            lower.Equals("musica") || lower.Equals("música"))
        {
            var suggestion = _habits.BuildMusicSuggestion();
            return new AssistantResponse
            {
                ReplyText = suggestion.Reason,
                Animation = SemanticAnimation.Music,
                CardToShow = BrainCardType.MusicPanel
            };
        }

        // 5. Play query on Spotify / Apple Music / YouTube Music
        var playMatch = Regex.Match(
            text,
            @"^(?:pon(?:er)?|reproduce|reproducir|escuchar|toca|play)\s+(.+)$",
            RegexOptions.IgnoreCase);

        if (playMatch.Success)
        {
            var rawQuery = playMatch.Groups[1].Value.Trim();
            MusicProvider? providerOverride = null;

            if (Regex.IsMatch(rawQuery, @"\ben\s+spotify\b", RegexOptions.IgnoreCase))
            {
                providerOverride = MusicProvider.Spotify;
                rawQuery = Regex.Replace(rawQuery, @"\ben\s+spotify\b", "", RegexOptions.IgnoreCase).Trim();
            }
            else if (Regex.IsMatch(rawQuery, @"\ben\s+apple\s*music\b", RegexOptions.IgnoreCase))
            {
                providerOverride = MusicProvider.AppleMusic;
                rawQuery = Regex.Replace(rawQuery, @"\ben\s+apple\s*music\b", "", RegexOptions.IgnoreCase).Trim();
            }
            else if (Regex.IsMatch(rawQuery, @"\ben\s+(?:youtube\s*music|yt\s*music|youtube)\b", RegexOptions.IgnoreCase))
            {
                providerOverride = MusicProvider.YouTubeMusic;
                rawQuery = Regex.Replace(rawQuery, @"\ben\s+(?:youtube\s*music|yt\s*music|youtube)\b", "", RegexOptions.IgnoreCase).Trim();
            }

            var result = _music.PlayQuery(rawQuery, providerOverride);
            return new AssistantResponse
            {
                ReplyText = result.Message,
                Animation = result.Success ? SemanticAnimation.Music : SemanticAnimation.Alert,
                CardToShow = BrainCardType.MusicPanel
            };
        }

        // 6. Open app
        var openMatch = Regex.Match(text, @"^(?:abre|abrir|inicia|iniciar|ejecuta|open)\s+(.+)$", RegexOptions.IgnoreCase);
        if (openMatch.Success)
        {
            var appQuery = openMatch.Groups[1].Value.Trim();
            if (appQuery.Contains("spotify", StringComparison.OrdinalIgnoreCase))
            {
                var res = _music.OpenProviderHome(MusicProvider.Spotify);
                return new AssistantResponse { ReplyText = res.Message, Animation = SemanticAnimation.Music };
            }
            if (appQuery.Contains("apple music", StringComparison.OrdinalIgnoreCase))
            {
                var res = _music.OpenProviderHome(MusicProvider.AppleMusic);
                return new AssistantResponse { ReplyText = res.Message, Animation = SemanticAnimation.Music };
            }
            if (appQuery.Contains("youtube music", StringComparison.OrdinalIgnoreCase))
            {
                var res = _music.OpenProviderHome(MusicProvider.YouTubeMusic);
                return new AssistantResponse { ReplyText = res.Message, Animation = SemanticAnimation.Music };
            }

            var resolved = _systemHelper.ResolveAppLaunchTarget(appQuery, _habits.Store.Apps.Values);
            bool launched = resolved is not null && _systemHelper.LaunchAppByName(appQuery, _habits.Store.Apps.Values);
            return new AssistantResponse
            {
                ReplyText = launched
                    ? $"Abriendo {resolved!.MatchedName}."
                    : $"No encontré \"{appQuery}\" entre tus aplicaciones instaladas.",
                Animation = launched ? SemanticAnimation.Pleased : SemanticAnimation.Search
            };
        }

        // 7. System health / Time / Help
        if (lower.Contains("estado del pc") || lower.Contains("estado pc") ||
            lower.Contains("cuánta ram") || lower.Contains("cuanta ram") ||
            lower.Contains("uso de memoria") || lower.Contains("batería") || lower.Contains("bateria"))
        {
            return new AssistantResponse
            {
                ReplyText = _systemHelper.GetSystemHealthSummary(),
                Animation = SemanticAnimation.Search
            };
        }

        if (Regex.IsMatch(lower, @"^(?:qué|que)\s+hora\s+es\??$") || lower.Equals("hora") || lower.Equals("fecha"))
        {
            return new AssistantResponse
            {
                ReplyText = $"Son las {DateTime.Now:HH:mm} del {DateTime.Now:dddd d 'de' MMMM}.",
                Animation = SemanticAnimation.Explain
            };
        }

        if (lower is "ayuda" or "help" or "qué puedes hacer" or "que puedes hacer")
        {
            return new AssistantResponse
            {
                ReplyText = "Puedes preguntarme cualquier cosa con IA, pedirme música (Spotify, Apple Music, YouTube Music), abrir programas, ver tus hábitos de inicio o poner temporizadores.",
                Animation = SemanticAnimation.Explain,
                CardToShow = BrainCardType.QuickActions
            };
        }

        // 9. Quick built-in math evaluator
        if (TryEvaluateMath(text, out string mathResult))
        {
            return new AssistantResponse
            {
                ReplyText = $"El resultado es {mathResult}.",
                Animation = SemanticAnimation.Explain
            };
        }

        // 10. AI Brain (LLM) with smart fallback to GratisSinClave if cloud key is missing
        string? lastErrorReason = null;
        if (_settings.Current.LlmEnabled && !string.IsNullOrWhiteSpace(_settings.Current.LlmEndpoint))
        {
            var llmResult = await QueryLlmCoreAsync(
                text,
                currentPack,
                _settings.Current.LlmEndpoint,
                _settings.Current.LlmModel,
                _settings.Current.LlmApiKey,
                includeHistory: true);

            if (!llmResult.Success && llmResult.MissingApiKey &&
                !_settings.Current.LlmEndpoint.Contains("pollinations.ai", StringComparison.OrdinalIgnoreCase))
            {
                // Auto-fallback to GratisSinClave so user still gets a live answer
                llmResult = await QueryLlmCoreAsync(
                    text,
                    currentPack,
                    "https://text.pollinations.ai/openai",
                    "openai-fast",
                    string.Empty,
                    includeHistory: true);
            }

            if (llmResult.Success && !string.IsNullOrWhiteSpace(llmResult.Content))
            {
                AppendHistory("user", text);
                AppendHistory("assistant", llmResult.Content);
                return new AssistantResponse
                {
                    ReplyText = llmResult.Content,
                    Animation = SemanticAnimation.Explain
                };
            }

            lastErrorReason = llmResult.ErrorReason;
        }

        // 11. Built-in conversational, joke, day-plan & fun-fact fallbacks
        if (TryBuiltInFunOrGreeting(lower, currentPack, out string funReply, out SemanticAnimation funAnim))
        {
            return new AssistantResponse
            {
                ReplyText = funReply,
                Animation = funAnim
            };
        }

        if (lower.Contains("dato curioso") || lower.Contains("sabías que") || lower.Contains("sabias que") || lower.Contains("curiosidad"))
        {
            var fact = await TryGetRandomFunFactAsync();
            return new AssistantResponse
            {
                ReplyText = fact,
                Animation = SemanticAnimation.Search
            };
        }

        // 12. Wikipedia ES + DuckDuckGo factual fallback
        var wikiSummary = await TryQueryWikipediaEsAsync(text) ?? await TryQueryDuckDuckGoAsync(text);
        if (!string.IsNullOrWhiteSpace(wikiSummary))
        {
            return new AssistantResponse
            {
                ReplyText = wikiSummary,
                Animation = SemanticAnimation.Search
            };
        }

        // 13. Informative diagnostic fallback
        string reasonSuffix = string.IsNullOrWhiteSpace(lastErrorReason)
            ? "Verifica tu conexión o revisa Configuración → Voz e IA."
            : lastErrorReason;

        return new AssistantResponse
        {
            ReplyText = $"No pude conectar con el cerebro de IA para responder \"{text}\". {reasonSuffix}",
            Animation = SemanticAnimation.Suggest,
            CardToShow = BrainCardType.QuickActions
        };
    }

    private bool TryBuiltInFunOrGreeting(
        string lower,
        CharacterPack pack,
        out string reply,
        out SemanticAnimation anim)
    {
        if (lower.Contains("chiste") || lower.Contains("hazme reir") || lower.Contains("hazme reír") || lower.Contains("cuentame algo gracioso") || lower.Contains("cuéntame algo gracioso"))
        {
            reply = BuiltInSpanishJokes[_jokeIndex % BuiltInSpanishJokes.Length];
            _jokeIndex++;
            anim = SemanticAnimation.Pleased;
            return true;
        }

        if (Regex.IsMatch(lower, @"^(?:hola|buenas|buenos d[ií]as|buenas tardes|buenas noches|hey|qué tal|que tal|c[oó]mo est[aá]s)\b"))
        {
            reply = $"¡Hola! Soy {pack.DisplayName}. ¿En qué te ayudo hoy? Pídeme música, abrir tus apps o pregúntame lo que necesites.";
            anim = SemanticAnimation.Greet;
            return true;
        }

        if (Regex.IsMatch(lower, @"^(?:gracias|muchas gracias|te pasaste|genial)\b"))
        {
            reply = "¡De nada! Aquí sigo por si necesitas algo más.";
            anim = SemanticAnimation.Pleased;
            return true;
        }

        if (lower.Contains("organiza mi d") || lower.Contains("organizar mi d") || lower.Contains("consejos breves para organizar"))
        {
            int hour = DateTime.Now.Hour;
            reply = hour switch
            {
                < 12 => "1) Define tu tarea más importante antes de abrir el correo. 2) Trabaja en bloques de 25 min (puedes usar 'pomodoro'). 3) Deja las reuniones o mensajes para después del mediodía.",
                < 19 => "1) Cierra primero lo que ya llevas avanzado antes de empezar algo nuevo. 2) Toma una pausa de 5 min con música tranquila. 3) Anota tus 2 pendientes clave para mañana.",
                _ => "1) Haz una lista rápida de 3 prioridades para mañana. 2) Cierra pestañas y apps que no necesites. 3) Desconecta con un poco de música chill para descansar bien."
            };
            anim = SemanticAnimation.Write;
            return true;
        }

        if (lower.Contains("quién eres") || lower.Contains("quien eres"))
        {
            reply = $"Soy {pack.DisplayName}: {pack.Tagline}.";
            anim = SemanticAnimation.Wave;
            return true;
        }

        reply = string.Empty;
        anim = SemanticAnimation.Explain;
        return false;
    }

    public static bool TryParseTimerCommand(string input, out TimeSpan duration, out string label)
    {
        duration = TimeSpan.Zero;
        label = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var lower = input.Trim().ToLowerInvariant();
        if (lower.Contains("pomodoro"))
        {
            duration = TimeSpan.FromMinutes(25);
            label = "Pomodoro";
            return true;
        }

        bool hasTimerIntent =
            lower.Contains("temporizador") ||
            lower.Contains("timer") ||
            lower.Contains("alarma") ||
            lower.Contains("avísame") ||
            lower.Contains("avisame") ||
            lower.Contains("recuérdame") ||
            lower.Contains("recuerdame") ||
            lower.Contains("cuenta atrás") ||
            lower.Contains("cuenta atras") ||
            lower.Contains("cuenta regresiva") ||
            lower.Contains("cronómetro") ||
            lower.Contains("cronometro");

        if (!hasTimerIntent) return false;

        int hours = 0, minutes = 0, seconds = 0;

        foreach (Match m in Regex.Matches(lower, @"(\d+)\s*(?:horas?|hrs?|h)\b"))
        {
            if (int.TryParse(m.Groups[1].Value, out int v)) hours += v;
        }
        foreach (Match m in Regex.Matches(lower, @"(\d+)\s*(?:minutos?|mins?|m)\b"))
        {
            if (int.TryParse(m.Groups[1].Value, out int v)) minutes += v;
        }
        foreach (Match m in Regex.Matches(lower, @"(\d+)\s*(?:segundos?|segs?|s)\b"))
        {
            if (int.TryParse(m.Groups[1].Value, out int v)) seconds += v;
        }

        if (hours == 0 && minutes == 0 && seconds == 0)
        {
            // Fallback: e.g. "temporizador de 5" -> assume minutes
            var bareNum = Regex.Match(lower, @"(?:de|en|para)\s+(\d+)\b");
            if (bareNum.Success && int.TryParse(bareNum.Groups[1].Value, out int v))
            {
                minutes = v;
            }
        }

        var total = TimeSpan.FromHours(hours) + TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
        if (total < TimeSpan.FromSeconds(1) || total > TimeSpan.FromHours(24))
            return false;

        duration = total;
        label = $"Temporizador ({FormatDurationCompact(total)})";
        return true;
    }

    public static string FormatDurationSpanish(TimeSpan ts)
    {
        var parts = new List<string>();
        int h = (int)ts.TotalHours;
        int m = ts.Minutes;
        int s = ts.Seconds;

        if (h > 0) parts.Add($"{h} {(h == 1 ? "hora" : "horas")}");
        if (m > 0) parts.Add($"{m} {(m == 1 ? "minuto" : "minutos")}");
        if (s > 0) parts.Add($"{s} {(s == 1 ? "segundo" : "segundos")}");

        return parts.Count switch
        {
            0 => "0 segundos",
            1 => parts[0],
            2 => $"{parts[0]} y {parts[1]}",
            _ => $"{parts[0]}, {parts[1]} y {parts[2]}"
        };
    }

    public static string FormatDurationCompact(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return ts.Minutes > 0 ? $"{(int)ts.TotalHours}h {ts.Minutes}m" : $"{(int)ts.TotalHours}h";
        if (ts.TotalMinutes >= 1)
            return ts.Seconds > 0 ? $"{(int)ts.TotalMinutes}m {ts.Seconds}s" : $"{(int)ts.TotalMinutes}m";
        return $"{ts.Seconds}s";
    }

    public static bool TryEvaluateMath(string input, out string formattedResult)
    {
        formattedResult = string.Empty;
        var match = Regex.Match(
            input.Trim(),
            @"^(?:cu[aá]nto\s+es|calcula(?:r)?|resuelve)?\s*([0-9\s\+\-\*\/\(\)\.\,]+)\??$",
            RegexOptions.IgnoreCase);

        if (!match.Success) return false;

        string expr = match.Groups[1].Value.Trim().Replace(',', '.');
        if (!Regex.IsMatch(expr, @"[\+\-\*\/]")) return false;
        if (!Regex.IsMatch(expr, @"^[0-9\s\+\-\*\/\(\)\.]+$")) return false;

        try
        {
            var dt = new DataTable();
            var value = dt.Compute(expr, string.Empty);
            if (value is null || value == DBNull.Value) return false;
            double num = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (double.IsNaN(num) || double.IsInfinity(num)) return false;

            formattedResult = num % 1 == 0
                ? ((long)num).ToString(CultureInfo.InvariantCulture)
                : Math.Round(num, 4).ToString(CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void AppendHistory(string role, string content)
    {
        _history.Add((role, content));
        if (_history.Count > 10)
        {
            _history.RemoveRange(0, _history.Count - 10);
        }
    }

    private static bool EndpointRequiresApiKey(string endpoint) =>
        endpoint.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase) ||
        endpoint.Contains("api.groq.com", StringComparison.OrdinalIgnoreCase) ||
        endpoint.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase);

    private async Task<LlmQueryResult> QueryLlmCoreAsync(
        string userPrompt,
        CharacterPack pack,
        string endpoint,
        string model,
        string apiKey,
        bool includeHistory)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return new LlmQueryResult(false, null, "No hay Endpoint URL configurado en Voz e IA.");
        }

        if (EndpointRequiresApiKey(endpoint) && string.IsNullOrWhiteSpace(apiKey))
        {
            return new LlmQueryResult(
                false,
                null,
                "Este proveedor requiere una API Key. Pégala en Configuración → Voz e IA o cambia a 'Gratis sin clave'.",
                MissingApiKey: true);
        }

        bool isPollinations = endpoint.Contains("pollinations.ai", StringComparison.OrdinalIgnoreCase);
        if (isPollinations && (string.IsNullOrWhiteSpace(model) || model.Equals("openai", StringComparison.OrdinalIgnoreCase)))
        {
            model = "openai-fast";
        }

        var first = await SendLlmRequestOnceAsync(userPrompt, pack, endpoint, model, apiKey, includeHistory, isPollinations);
        if (first.Success) return first;

        // Pollinations occasional 402/429 cooldown or empty reasoning truncation: retry once after short backoff
        if (isPollinations && (first.StatusCode is 402 or 429 || string.IsNullOrWhiteSpace(first.Content)))
        {
            await Task.Delay(2500);
            var retry = await SendLlmRequestOnceAsync(userPrompt, pack, endpoint, "openai-fast", apiKey, includeHistory, isPollinations);
            if (retry.Success) return retry;
            return retry;
        }

        return first;
    }

    private async Task<LlmQueryResult> SendLlmRequestOnceAsync(
        string userPrompt,
        CharacterPack pack,
        string endpoint,
        string model,
        string apiKey,
        bool includeHistory,
        bool isPollinations)
    {
        try
        {
            var messages = new List<object>
            {
                new
                {
                    role = "system",
                    content =
                        $"{pack.PersonalityPrompt} " +
                        $"Fecha y hora actual: {DateTime.Now:dddd d 'de' MMMM yyyy, HH:mm}. " +
                        "Responde siempre en español de forma clara, útil y concisa (máximo 3 o 4 frases salvo que el usuario pida más detalle)."
                }
            };

            if (includeHistory)
            {
                foreach (var (role, content) in _history)
                {
                    messages.Add(new { role, content });
                }
            }

            messages.Add(new { role = "user", content = userPrompt });

            object payload = isPollinations
                ? new
                {
                    model = string.IsNullOrWhiteSpace(model) ? "openai-fast" : model,
                    messages,
                    temperature = 0.7
                }
                : new
                {
                    model = string.IsNullOrWhiteSpace(model) ? "llama3.2" : model,
                    messages,
                    temperature = 0.7,
                    max_tokens = 500
                };

            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }

            using var resp = await SharedHttp.SendAsync(req);
            int status = (int)resp.StatusCode;
            if (!resp.IsSuccessStatusCode)
            {
                string errMsg = status switch
                {
                    401 or 403 => "API Key inválida o sin permisos (HTTP " + status + "). Revisa Configuración → Voz e IA.",
                    402 or 429 => "El servicio gratuito alcanzó un límite temporal (HTTP " + status + "). Intenta de nuevo en unos segundos o usa Ollama/Gemini.",
                    404 => "Endpoint o modelo no encontrado (HTTP 404). Revisa la URL y el nombre del modelo.",
                    _ => $"Error HTTP {status} del proveedor de IA."
                };
                return new LlmQueryResult(false, null, errMsg, status);
            }

            var body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);

            string? rawReply = null;
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var msgEl = choices[0].GetProperty("message");
                if (msgEl.TryGetProperty("content", out var contentEl))
                {
                    rawReply = contentEl.GetString();
                }
            }
            else if (doc.RootElement.TryGetProperty("message", out var msg) &&
                     msg.TryGetProperty("content", out var content))
            {
                rawReply = content.GetString();
            }

            if (string.IsNullOrWhiteSpace(rawReply))
            {
                return new LlmQueryResult(false, null, "El modelo devolvió una respuesta vacía.", status);
            }

            string cleaned = Regex.Replace(rawReply, @"<think>[\s\S]*?</think>", string.Empty, RegexOptions.IgnoreCase).Trim();
            string finalText = string.IsNullOrWhiteSpace(cleaned) ? rawReply.Trim() : cleaned;
            return new LlmQueryResult(true, finalText, null, status);
        }
        catch (TaskCanceledException)
        {
            return new LlmQueryResult(false, null, "El proveedor de IA tardó demasiado en responder (timeout).");
        }
        catch (HttpRequestException)
        {
            string msg = endpoint.Contains("localhost", StringComparison.OrdinalIgnoreCase) || endpoint.Contains("127.0.0.1")
                ? "No se pudo conectar con el servidor local (¿está abierto Ollama en localhost:11434?)."
                : "Sin conexión con el servidor de IA. Revisa tu internet o la URL del proveedor.";
            return new LlmQueryResult(false, null, msg);
        }
        catch (Exception ex)
        {
            return new LlmQueryResult(false, null, $"Error inesperado: {ex.Message}");
        }
    }

    private static async Task<string?> TryQueryWikipediaEsAsync(string question)
    {
        try
        {
            string query = Regex.Replace(
                question.Trim(),
                @"^(?:qu[eé]\s+es|qui[eé]n\s+(?:es|fue)|d[oó]nde\s+est[aá]|cu[aá]l\s+es|explica(?:me)?|h[aá]blame\s+(?:de|sobre)|historia\s+de|busca)\s+",
                string.Empty,
                RegexOptions.IgnoreCase);
            query = query.TrimEnd('?', '!', '.', ' ');
            if (query.Length < 2) return null;

            string searchUrl = $"https://es.wikipedia.org/w/api.php?action=opensearch&search={Uri.EscapeDataString(query)}&limit=1&format=json";
            using var searchResp = await SharedHttp.GetAsync(searchUrl);
            if (!searchResp.IsSuccessStatusCode) return null;

            var searchJson = await searchResp.Content.ReadAsStringAsync();
            using var searchDoc = JsonDocument.Parse(searchJson);
            if (searchDoc.RootElement.ValueKind != JsonValueKind.Array || searchDoc.RootElement.GetArrayLength() < 2)
                return null;

            var titles = searchDoc.RootElement[1];
            if (titles.GetArrayLength() == 0) return null;

            string? bestTitle = titles[0].GetString();
            if (string.IsNullOrWhiteSpace(bestTitle)) return null;

            string summaryUrl = $"https://es.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(bestTitle)}";
            using var sumResp = await SharedHttp.GetAsync(summaryUrl);
            if (!sumResp.IsSuccessStatusCode) return null;

            var sumJson = await sumResp.Content.ReadAsStringAsync();
            using var sumDoc = JsonDocument.Parse(sumJson);
            if (!sumDoc.RootElement.TryGetProperty("extract", out var extractEl)) return null;

            string? extract = extractEl.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(extract)) return null;

            var sentences = Regex.Split(extract, @"(?<=[\.\!\?])\s+");
            return string.Join(" ", sentences.Take(2));
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> TryQueryDuckDuckGoAsync(string question)
    {
        try
        {
            string q = question.Trim().TrimEnd('?', '!', '.', ' ');
            if (q.Length < 2) return null;

            string url = $"https://api.duckduckgo.com/?q={Uri.EscapeDataString(q)}&format=json&no_html=1&skip_disambig=1";
            using var resp = await SharedHttp.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("AbstractText", out var absEl))
            {
                string? abs = absEl.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(abs))
                {
                    var sentences = Regex.Split(abs, @"(?<=[\.\!\?])\s+");
                    return string.Join(" ", sentences.Take(2));
                }
            }
        }
        catch
        {
            // Ignore.
        }
        return null;
    }

    private async Task<string> TryGetRandomFunFactAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var resp = await SharedHttp.GetAsync("https://es.wikipedia.org/api/rest_v1/page/random/summary", cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync(cts.Token);
                using var doc = JsonDocument.Parse(json);
                string? title = doc.RootElement.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                string? extract = doc.RootElement.TryGetProperty("extract", out var eEl) ? eEl.GetString() : null;
                if (!string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(extract))
                {
                    var sentences = Regex.Split(extract.Trim(), @"(?<=[\.\!\?])\s+");
                    string summary = string.Join(" ", sentences.Take(2));
                    if (summary.Length >= 30)
                    {
                        return $"¿Sabías esto sobre {title}? {summary}";
                    }
                }
            }
        }
        catch
        {
            // Fall back to curated offline fun facts.
        }

        string fact = BuiltInFunFacts[_factIndex % BuiltInFunFacts.Length];
        _factIndex++;
        return fact;
    }
}
