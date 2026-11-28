using System.Net.Http.Headers;
using System.Text.Json;
using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Contenu d'une photo téléchargée.</summary>
public sealed record PhotoContent(byte[] Bytes, string ContentType);

// Photos de l'état des articles au dépôt.
public sealed partial class PressingApiClient
{
    /// <summary>Ajoute une photo (JPEG, PNG ou WEBP, 5 Mo max, 10 par article) ; 400 si le fichier est refusé.</summary>
    public async Task<ItemPhotoDto?> UploadItemPhotoAsync(
        int orderId, int itemId, byte[] content, string fileName, string? caption = null, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", string.IsNullOrWhiteSpace(fileName) ? "photo" : Path.GetFileName(fileName));
        if (!string.IsNullOrWhiteSpace(caption)) form.Add(new StringContent(caption), "caption");

        byte[] bytes = (await SendRawAsync(HttpMethod.Post, $"api/orders/{orderId}/items/{itemId}/photos", form, ct)).Bytes;
        return bytes.Length == 0 ? null : JsonSerializer.Deserialize<ItemPhotoDto>(bytes, ApiJson.Options);
    }

    public Task<List<ItemPhotoDto>?> GetItemPhotosAsync(int orderId, int itemId, CancellationToken ct = default) =>
        GetAsync<List<ItemPhotoDto>>($"api/orders/{orderId}/items/{itemId}/photos", ct);

    public Task<List<ItemPhotoDto>?> GetOrderPhotosAsync(int orderId, CancellationToken ct = default) =>
        GetAsync<List<ItemPhotoDto>>($"api/orders/{orderId}/photos", ct);

    public async Task<PhotoContent> GetPhotoAsync(int photoId, CancellationToken ct = default)
    {
        var (bytes, type) = await SendRawAsync(HttpMethod.Get, $"api/photos/{photoId}", null, ct);
        return new PhotoContent(bytes, type);
    }

    /// <summary>Supprime une photo (responsable ou administrateur).</summary>
    public async Task DeletePhotoAsync(int photoId, CancellationToken ct = default) =>
        await SendRawAsync(HttpMethod.Delete, $"api/photos/{photoId}", null, ct);

    /// <summary>Photos d'une commande du client connecté ; <c>null</c> si introuvable (404).</summary>
    public async Task<List<ItemPhotoDto>?> GetPortalOrderPhotosAsync(int orderId, CancellationToken ct = default)
    {
        try { return await GetAsync<List<ItemPhotoDto>>($"api/portal/orders/{orderId}/photos", ct); }
        catch (ApiException ex) when (ex.IsNotFound) { return null; }
    }

    /// <summary>Photo d'une commande du client connecté ; <c>null</c> si introuvable (404).</summary>
    public async Task<PhotoContent?> GetPortalPhotoAsync(int photoId, CancellationToken ct = default)
    {
        try
        {
            var (bytes, type) = await SendRawAsync(HttpMethod.Get, $"api/portal/photos/{photoId}", null, ct);
            return new PhotoContent(bytes, type);
        }
        catch (ApiException ex) when (ex.IsNotFound) { return null; }
    }

    /// <summary>Requête avec corps déjà construit (multipart) ou sans corps ; retourne les octets et le type de contenu de la réponse.</summary>
    private async Task<(byte[] Bytes, string ContentType)> SendRawAsync(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        string? token = Token;
        bool authenticated = !string.IsNullOrEmpty(token);
        if (authenticated) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrWhiteSpace(ForwardedFor)) request.Headers.TryAddWithoutValidation("X-Forwarded-For", ForwardedFor.Trim());

        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            byte[] bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return (bytes, response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");

            var error = ApiException.FromResponse(response.StatusCode,
                bytes.Length == 0 ? null : System.Text.Encoding.UTF8.GetString(bytes));
            if (authenticated && error.IsUnauthorized) RaiseUnauthorized();
            throw error;
        }
        catch (HttpRequestException ex)
        {
            throw ApiException.Unreachable(BaseUrl, ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw ApiException.Unreachable(BaseUrl, ex);
        }
    }

    private void RaiseUnauthorized() => Unauthorized?.Invoke(this, EventArgs.Empty);
}
