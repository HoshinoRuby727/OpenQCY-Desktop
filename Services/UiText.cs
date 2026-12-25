using System.Globalization;

namespace OpenQCY_Desktop.Services;

/// <summary>
/// Interface translations. English strings are the keys, so anything untranslated stays readable
/// and saved profiles are independent of the display language.
/// </summary>
public static class UiText
{
    /// <summary>Set to a culture name such as "en" to override the Windows display language.</summary>
    public const string LanguageVariable = "OPENQCY_LANGUAGE";

    // Lazy because static fields initialize in textual order and the table is declared further down.
    private static readonly Lazy<IReadOnlyDictionary<string, string>?> Current =
        new(() => ForCulture(DetectCulture()));

    /// <summary>Translates a string into the detected language.</summary>
    public static string T(string text) =>
        Current.Value is { } table && table.TryGetValue(text, out var translated) ? translated : text;

    /// <summary>Translates a composite format string, then fills in its arguments.</summary>
    public static string F(string format, params object[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, T(format), arguments);

    /// <summary>Returns the table for a culture, or null when the interface should be English.</summary>
    internal static IReadOnlyDictionary<string, string>? ForCulture(CultureInfo culture) =>
        culture.TwoLetterISOLanguageName == "pt" ? Portuguese : null;

    private static CultureInfo DetectCulture()
    {
        var requested = Environment.GetEnvironmentVariable(LanguageVariable);
        if (!string.IsNullOrWhiteSpace(requested))
        {
            try
            {
                return CultureInfo.GetCultureInfo(requested);
            }
            catch (CultureNotFoundException)
            {
            }
        }

        // Follows the Windows display language of the current user.
        return CultureInfo.CurrentUICulture;
    }

    internal static readonly IReadOnlyDictionary<string, string> Portuguese =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Noise cancellation"] = "Cancelamento",
            ["Transparency"] = "Transparência",
            ["Normal"] = "Normal",
            ["Adaptive"] = "Adaptativo",
            ["Indoor"] = "Ambiente interno",
            ["Commuting"] = "Deslocamento",
            ["Noisy environment"] = "Ambiente ruidoso",
            ["Anti-wind"] = "Anti-vento",
            ["Spatial audio"] = "Som espacial",
            ["Default"] = "Padrão",
            ["Soft stage"] = "Palco suave",
            ["Pop"] = "Pop",
            ["Bass boost"] = "Graves fortes",
            ["Rock"] = "Rock",
            ["Soft"] = "Suave",
            ["Classical"] = "Clássico",
            ["Custom"] = "Personalizado",
            ["No action"] = "Sem ação",
            ["Play / pause"] = "Reproduzir / pausar",
            ["Previous track"] = "Faixa anterior",
            ["Next track"] = "Próxima faixa",
            ["Voice assistant"] = "Assistente de voz",
            ["Volume up"] = "Aumentar volume",
            ["Volume down"] = "Diminuir volume",
            ["Game mode"] = "Modo jogo",
            ["Noise control"] = "Controle de ruído",
            ["Never"] = "Nunca",
            ["5 minutes"] = "5 minutos",
            ["15 minutes"] = "15 minutos",
            ["30 minutes"] = "30 minutos",
            ["1 hour"] = "1 hora",
            ["90 minutes"] = "90 minutos",
            ["2 hours"] = "2 horas",
            ["Applying {0}…"] = "Aplicando {0}…",
            ["Connected, but part of the profile was not applied: {0}"] = "Conectado, mas parte do perfil não foi aplicada: {0}",
            ["L {0:F0}"] = "E {0:F0}",
            ["R {0:F0}"] = "D {0:F0}",
            ["Not confirmed by the earbuds: {0}"] = "Não confirmado pelos fones: {0}",
            ["{0} confirmed by the earbuds"] = "{0}: confirmado pelos fones",
            ["Automatic power off confirmed by the earbuds"] = "Desligamento automático confirmado pelos fones",
            ["Automatic reading failed; trying again shortly"] = "A leitura automática falhou; tentando novamente em breve",
            ["Availability checked on connection"] = "Disponibilidade verificada ao conectar",
            ["Battery detected from the earbuds' advertisement"] = "Bateria detectada pelo anúncio dos fones",
            ["Bluetooth operation canceled."] = "Operação Bluetooth cancelada.",
            ["Center"] = "Centro",
            ["Channel balance confirmed by the earbuds"] = "Balanço dos canais confirmado pelos fones",
            ["Connecting to the QCY A001 service"] = "Conectando ao serviço QCY A001",
            ["Control connection closed"] = "Conexão de controle encerrada",
            ["Control disconnected"] = "Controle desconectado",
            ["Could not change the startup setting."] = "Não foi possível alterar a inicialização automática.",
            ["Could not read the startup setting."] = "Não foi possível consultar a inicialização automática.",
            ["Current earbud state loaded"] = "Estado atual dos fones carregado",
            ["Custom curve available through the control channel · presets not exposed by the firmware"] = "Curva personalizada disponível pelo canal de controle · presets não expostos pelo firmware",
            ["Custom curve available · presets not exposed by the firmware"] = "Curva personalizada disponível · presets não expostos pelo firmware",
            ["Custom equalizer confirmed by the earbuds"] = "Equalizador personalizado confirmado pelos fones",
            ["Equalizer confirmed by the earbuds"] = "Equalizador confirmado pelos fones",
            ["Equalizer control channel not found"] = "Canal de controle do equalizador não encontrado",
            ["Equalizer reset — click Apply"] = "Equalizador zerado — clique em Aplicar",
            ["Equalizer saved — connect the earbuds to apply it"] = "Equalizador salvo — conecte os fones para aplicá-lo",
            ["Game mode confirmed by the earbuds"] = "Modo jogo confirmado pelos fones",
            ["Gestures confirmed by the earbuds"] = "Gestos confirmados pelos fones",
            ["LDAC sent to the earbuds; the earbuds may restart the connection"] = "LDAC enviado aos fones; eles podem reiniciar a conexão",
            ["Last overall estimate stored by Windows"] = "Última estimativa geral armazenada pelo Windows",
            ["Local preferences loaded"] = "Preferências locais carregadas",
            ["Locator started — press Stop when you find the earbuds"] = "Localizador iniciado — clique em Parar ao encontrar os fones",
            ["Locator stopped"] = "Localizador parado",
            ["Looking for a recent battery reading"] = "Procurando uma leitura recente da bateria",
            ["Looking for earbuds already known to Windows…"] = "Procurando fones já conhecidos pelo Windows…",
            ["Looking for the control channel advertisement"] = "Procurando anúncio do canal de controle",
            ["Looking for the saved control channel"] = "Procurando canal de controle salvo",
            ["Multipoint sent to the earbuds; the earbuds may restart the connection"] = "Multiponto enviado aos fones; eles podem reiniciar a conexão",
            ["No reading — open the case or remove an earbud to advertise the battery"] = "Sem leitura — abra o estojo ou retire um fone para anunciar a bateria",
            ["Opens in the background, in the notification area only."] = "Abre em segundo plano, somente na bandeja.",
            ["Overall Windows estimate; open the case to read each earbud and the case"] = "Estimativa geral do Windows; abra o estojo para ler cada fone e o estojo",
            ["Overall estimate provided by Windows; connecting to read each side"] = "Estimativa geral fornecida pelo Windows; conectando para ler cada lado",
            ["Preferences saved on this PC"] = "Preferências salvas neste PC",
            ["Preset confirmed by the earbuds"] = "Preset confirmado pelos fones",
            ["Presets and custom curve available"] = "Presets e curva personalizada disponíveis",
            ["Profile applied and confirmed by the earbuds"] = "Perfil aplicado e confirmado pelos fones",
            ["Profile confirmed by the earbuds"] = "Perfil confirmado pelos fones",
            ["Profile saved — connect the earbuds to apply it"] = "Perfil salvo — conecte os fones para aplicá-lo",
            ["Prompt volume confirmed by the earbuds"] = "Volume dos avisos confirmado pelos fones",
            ["QCY control channel connected and validated"] = "Canal de controle QCY conectado e validado",
            ["QCY control connected"] = "Controle QCY conectado",
            ["QCY earbuds"] = "Fones QCY",
            ["Reading settings and battery"] = "Lendo configurações e bateria",
            ["Ready to find the QCY control channel"] = "Pronto para procurar o canal de controle QCY",
            ["Reapplying the saved profile to the earbuds…"] = "Reaplicando o perfil salvo nos fones…",
            ["Sending to the earbuds…"] = "Enviando aos fones…",
            ["Showing the last reading received from the earbuds"] = "Exibindo a última leitura recebida dos fones",
            ["Sleep mode confirmed by the earbuds"] = "Modo sono confirmado pelos fones",
            ["The earbuds are not connected."] = "Os fones não estão conectados.",
            ["The earbuds were not cached; scanning for BLE advertisements…"] = "Os fones não estavam no cache; procurando anúncios BLE…",
            ["The earbuds were not found in the Windows cache and did not advertise their control channel. Put them in the case, reopen it, and try again."] = "Os fones não apareceram no cache do Windows nem anunciaram o canal de controle. Guarde-os no estojo, abra-o novamente e tente outra vez.",
            ["The final reading does not match the latest selection."] = "A leitura final não corresponde à última escolha.",
            ["This firmware does not expose a compatible equalizer channel"] = "Este firmware não expõe um canal de equalizador compatível",
            ["This firmware supports the custom curve but does not expose presets"] = "Este firmware aceita a curva personalizada, mas não expõe presets",
            ["Updates automatically while the control channel is connected"] = "Atualiza automaticamente enquanto o controle estiver conectado",
            ["Wear detection disabled on the earbuds"] = "Detecção de uso desligada nos fones",
            ["Wear detection enabled on the earbuds"] = "Detecção de uso ligada nos fones",
            ["Will not start automatically with Windows."] = "Não será iniciado automaticamente com o Windows.",
            ["Will start in the background, in the notification area only."] = "Será iniciado em segundo plano, somente na bandeja.",
            ["Wind detection confirmed by the earbuds"] = "Detecção de vento confirmada pelos fones",
            ["Windows blocked Bluetooth access for the app."] = "O Windows bloqueou o acesso Bluetooth ao aplicativo.",
            ["Your preferences remain saved on this PC"] = "As preferências continuam salvas neste PC",
            ["Apply profile"] = "Aplicar perfil",
            ["Apply"] = "Aplicar",
            ["Automatic power off"] = "Desligamento automático",
            ["Available when the earbuds’ gesture channel is connected."] = "Disponível quando o canal de gestos dos fones estiver conectado.",
            ["BLE scanning, A001 service, and QCY notifications."] = "Varredura BLE, serviço A001 e notificações QCY.",
            ["Blocks accidental gestures while enabled."] = "Bloqueia toques acidentais enquanto estiver ativo.",
            ["Bluetooth control"] = "Controle Bluetooth",
            ["Cancellation mode"] = "Modo de cancelamento",
            ["Case"] = "Estojo",
            ["Channel balance"] = "Balanço dos canais",
            ["Choose the best profile for your surroundings."] = "Escolha o perfil ideal para o ambiente.",
            ["Close panel"] = "Fechar painel",
            ["Connect / refresh"] = "Conectar / atualizar",
            ["Connect to two devices at the same time."] = "Conexão simultânea com dois dispositivos.",
            ["Connection"] = "Conexão",
            ["Control channel"] = "Canal de controle",
            ["Controls"] = "Controles",
            ["Customize each gesture without relying on the mobile app."] = "Personalize cada gesto sem depender do aplicativo do celular.",
            ["Disconnect"] = "Desconectar",
            ["Double tap · left"] = "Toque duplo · esquerdo",
            ["Double tap · right"] = "Toque duplo · direito",
            ["Equalizer"] = "Equalizador",
            ["Exit OpenQCY"] = "Sair do OpenQCY",
            ["Find my earbuds"] = "Encontrar meus fones",
            ["General"] = "Geral",
            ["Good to see you."] = "Bom te ver por aqui.",
            ["Keep your phone and PC ready to switch playback."] = "Mantenha celular e PC prontos para alternar a reprodução.",
            ["Keeps your setup consistent even after using the mobile app."] = "Mantém sua configuração estável mesmo depois de usar o celular.",
            ["Left"] = "Esquerdo",
            ["Local BLE control"] = "Controle BLE local",
            ["Local control · no account or firmware"] = "Local · sem conta nem firmware",
            ["Local profile"] = "Perfil local",
            ["Makes the earbuds signal their location on supported models. Take them out of your ears first."] = "Faz os fones sinalizarem onde estão, nos modelos compatíveis. Retire-os dos ouvidos antes.",
            ["Manage how the earbuds behave between your PC and phone."] = "Gerencie o comportamento dos fones entre o PC e o celular.",
            ["Multipoint"] = "Multiponto",
            ["Noise control strength"] = "Intensidade do controle de ruído",
            ["Open settings"] = "Abrir configurações",
            ["Open source · no account · no firmware updates · not affiliated with QCY"] = "Código aberto · sem conta · sem atualização de firmware · sem afiliação com a QCY",
            ["OpenQCY will reapply these preferences when the earbuds connect to your PC."] = "O OpenQCY reaplicará estas preferências quando os fones se conectarem ao PC.",
            ["Overview"] = "Visão geral",
            ["Persistence, startup, and project information."] = "Persistência, inicialização e informações do projeto.",
            ["Persistent profile"] = "Perfil persistente",
            ["Prefer high quality when the profile is available."] = "Prioriza alta qualidade quando o perfil estiver disponível.",
            ["Preferences are stored only on this computer."] = "As preferências são armazenadas somente neste computador.",
            ["Press and hold · left"] = "Pressionar e segurar · esquerdo",
            ["Press and hold · right"] = "Pressionar e segurar · direito",
            ["Prioritizes low latency for games and videos on your PC."] = "Prioriza baixa latência para jogos e vídeos no PC.",
            ["Prompt volume"] = "Volume dos avisos",
            ["Reapply automatically"] = "Reaplicar automaticamente",
            ["Reapply on connection"] = "Reaplicar ao conectar",
            ["Refresh status"] = "Atualizar estado",
            ["Reset"] = "Redefinir",
            ["Restores your profile whenever the earbuds appear in Windows."] = "Restaura seu perfil sempre que os fones aparecerem no Windows.",
            ["Right"] = "Direito",
            ["Run at Windows startup"] = "Executar com o Windows",
            ["Save now"] = "Salvar agora",
            ["Select a mode to switch. Your choice is saved across restarts."] = "Selecione um modo. A escolha fica salva ao reiniciar.",
            ["Shift the volume toward the left or right earbud."] = "Desloque o volume para o fone esquerdo ou direito.",
            ["Single tap · left"] = "Toque único · esquerdo",
            ["Single tap · right"] = "Toque único · direito",
            ["Sleep mode"] = "Modo sono",
            ["Softens wind noise while active noise cancellation is enabled."] = "Suaviza o ruído do vento enquanto o cancelamento ativo estiver ligado.",
            ["Sound"] = "Som",
            ["Start"] = "Iniciar",
            ["Stop"] = "Parar",
            ["Strength"] = "Intensidade",
            ["Timeout configured in the earbuds’ power manager."] = "Tempo configurado no gerenciador de energia dos fones.",
            ["Tones and voice prompts from the earbuds."] = "Tons e avisos de voz dos fones.",
            ["Touch controls"] = "Controles por toque",
            ["Triple tap · left"] = "Toque triplo · esquerdo",
            ["Triple tap · right"] = "Toque triplo · direito",
            ["Tune the sound signature and listening modes."] = "Ajuste a assinatura sonora e os modos de audição.",
            ["Turn it off to prevent automatic pauses when removing or reinserting an earbud."] = "Desligue para evitar pausas automáticas ao retirar ou recolocar um fone.",
            ["Turn it off to prevent pauses when removing or reinserting either earbud."] = "Desligue para evitar pausas ao retirar ou recolocar qualquer um dos fones.",
            ["VALIDATED QCY CONTROL"] = "CONTROLE QCY VALIDADO",
            ["Wear detection"] = "Detecção de uso",
            ["Wind reduction"] = "Redução de vento",
            ["Your QCY earbuds, now controlled from your PC."] = "Seus fones QCY, agora sob controle do PC.",
            ["synced with the earbuds"] = "sincronizado com os fones",
        };
}
