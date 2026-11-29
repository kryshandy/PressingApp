using System.Text.Json;

namespace Pressing.Core.Hosting;

/// <summary>Lecture de l'API locale de ngrok (http://127.0.0.1:4040/api/tunnels) : adresse publique https du tunnel.</summary>
public static class NgrokApi
{
    public const string DefaultBaseUrl = "http://127.0.0.1:4040";

    /// <summary>Adresse publique https d'un tunnel (filtrée par port local si <paramref name="localPort"/> est donné), ou null.</summary>
    public static string? ParsePublicUrl(string? json, int? localPort = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("tunnels", out JsonElement tunnels) || tunnels.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (JsonElement tunnel in tunnels.EnumerateArray())
            {
                if (!tunnel.TryGetProperty("public_url", out JsonElement urlElement) || urlElement.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string url = urlElement.GetString()!.Trim().TrimEnd('/');
                if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (localPort is { } port && tunnel.TryGetProperty("config", out JsonElement config)
                    && config.TryGetProperty("addr", out JsonElement addr) && addr.ValueKind == JsonValueKind.String
                    && !(addr.GetString() ?? string.Empty).TrimEnd('/').EndsWith(":" + port, StringComparison.Ordinal))
                {
                    continue;
                }

                return url;
            }
        }
        catch (JsonException)
        {
            // Réponse inattendue : pas d'adresse.
        }

        return null;
    }

    /// <summary>Interroge ngrok jusqu'à obtenir l'adresse publique ou jusqu'au délai ; null si rien n'est apparu.</summary>
    public static async Task<string?> WaitForPublicUrlAsync(HttpClient http, string baseUrl, TimeSpan timeout, int? localPort = null,
        Func<bool>? hasExited = null, CancellationToken ct = default)
    {
        DateTime limit = DateTime.UtcNow + timeout;
        string url = baseUrl.TrimEnd('/') + "/api/tunnels";
        while (DateTime.UtcNow < limit && !ct.IsCancellationRequested)
        {
            try
            {
                using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(TimeSpan.FromSeconds(3));
                string json = await http.GetStringAsync(url, attempt.Token);
                string? found = ParsePublicUrl(json, localPort);
                if (found is not null)
                {
                    return found;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                // ngrok démarre encore : on réessaie.
            }

            if (hasExited?.Invoke() == true)
            {
                return null;
            }

            try
            {
                await Task.Delay(500, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        return null;
    }
}
