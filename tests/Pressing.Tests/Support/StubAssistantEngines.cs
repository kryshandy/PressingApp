using System.Text.Json;
using Pressing.Core.Assistant;
using Pressing.Core.Dtos;

namespace Pressing.Tests.Support;

/// <summary>Reconnaissance vocale factice pour les tests d'intégration : aucun moteur réel n'est lancé.</summary>
public sealed class StubSpeechToText : ISpeechToText, IM2SpeechToText
{
    public string Text { get; set; } = "dépôt pour Mme Ngo, deux chemises lavage repassage";
    public bool Ready { get; set; } = true;

    /// <summary>Simule un moteur arrêté : lève <see cref="AssistantUnavailableException"/>.</summary>
    public bool Stopped { get; set; }

    public int Calls { get; private set; }

    Task<SpeechTranscription> ISpeechToText.TranscribeAsync(Stream wav, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(new SpeechTranscription(Text, 0, 0, string.IsNullOrWhiteSpace(Text)));
    }

    public Task<string> TranscribeAsync(Stream wav, CancellationToken ct = default)
    {
        if (Stopped) throw new AssistantUnavailableException();
        Calls++;
        return Task.FromResult(Text);
    }

    public Task<bool> IsReadyAsync(CancellationToken ct = default) => Task.FromResult(Ready && !Stopped);
}

/// <summary>Extraction d'intention factice : renvoie l'intention configurée et mémorise ce qu'elle a reçu.</summary>
public sealed class StubIntentExtractor : IIntentExtractor, IM2IntentExtractor
{
    public AssistantIntentDto Intent { get; set; } = new(
        Intent: AssistantIntents.CreateOrder,
        Client: new AssistantClientDto("Zorro", null),
        Items: [new AssistantItemDto("Chemise", "lavage repassage", 2, false)],
        Confidence: 0.92);

    public bool Ready { get; set; } = true;
    public bool Stopped { get; set; }
    public string? LastText { get; private set; }
    public CatalogHints? LastHints { get; private set; }

    public Task<AssistantIntentDto> ExtractDtoAsync(string text, AssistantCatalogHints hints, CancellationToken ct)
    {
        if (Stopped) throw new AssistantUnavailableException();
        LastText = text;
        LastHints = new CatalogHints(hints.Categories, hints.Services);
        return Task.FromResult(Intent);
    }

    Task<AssistantIntentDto> IM2IntentExtractor.ExtractAsync(string text, AssistantCatalogHints hints, CancellationToken ct) =>
        ExtractDtoAsync(text, hints, ct);

    Task<AssistantIntentDto> IIntentExtractor.ExtractAsync(string texte, AssistantCatalogHints hints, CancellationToken cancellationToken) =>
        ExtractDtoAsync(texte, hints, cancellationToken);

    Task<IntentExtraction> IIntentExtractor.ExtractAsync(string texte, CatalogHints catalog, CancellationToken cancellationToken)
    {
        if (Stopped) throw new AssistantUnavailableException();
        LastText = texte;
        LastHints = catalog;
        IntentPayload payload = Intent.FromDto();
        return Task.FromResult(new IntentExtraction(JsonSerializer.Serialize(payload), payload, []));
    }

    public Task<bool> IsReadyAsync(CancellationToken ct = default) => Task.FromResult(Ready && !Stopped);
}
