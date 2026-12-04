namespace Pressing.Desktop.Services;

/// <summary>Paramètre de navigation : ouvrir la fenêtre de création dès l'écran chargé (« nouvelle dépense » dictée).</summary>
public sealed class VoiceCreateRequest
{
    public static readonly VoiceCreateRequest Instance = new();

    private VoiceCreateRequest()
    {
    }
}
