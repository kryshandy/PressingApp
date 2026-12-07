using System.Net.Http.Headers;
using Pressing.Core.Branding;

namespace Pressing.Client;

/// <summary>Identité visuelle de l'enseigne (GET /api/public/branding).</summary>
public sealed record BrandingInfo(string Name, string Slogan, BrandPalette Palette, string? LogoVersion);

public sealed partial class PressingApiClient
{
    public Task<BrandingInfo?> GetBrandingAsync(CancellationToken ct = default) =>
        GetAsync<BrandingInfo>("api/public/branding", ct);

    public Task<byte[]> GetBrandingLogoAsync(CancellationToken ct = default) =>
        GetBytesAsync("api/public/branding/logo", ct);

    /// <summary>Remplace le logo (PNG ou JPEG, 1 Mo au plus).</summary>
    public async Task UploadBrandingLogoAsync(byte[] image, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "api/admin/branding/logo");
        if (!string.IsNullOrEmpty(Token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        request.Content = new ByteArrayContent(image);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return;
            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw ApiException.FromResponse(response.StatusCode, body.Length == 0 ? null : body);
        }
        catch (HttpRequestException ex)
        {
            throw ApiException.Unreachable(BaseUrl, ex);
        }
    }

    public Task DeleteBrandingLogoAsync(CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, "api/admin/branding/logo", null, false, ct);
}
