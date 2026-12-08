using System.Diagnostics;
using Pressing.Client;

namespace Pressing.Desktop.Services;

/// <summary>Téléchargement et ouverture des reçus PDF.</summary>
public static class ReceiptService
{
    /// <summary>Enregistre le reçu dans le dossier temporaire et retourne son chemin.</summary>
    public static Task<string> DownloadAsync(PressingApiClient api, int orderId, string ticket) =>
        SaveAsync(api.GetReceiptPdfAsync(orderId), "recu", ticket);

    /// <summary>Télécharge puis ouvre le reçu avec le lecteur PDF par défaut.</summary>
    public static async Task<string> OpenAsync(PressingApiClient api, int orderId, string ticket) =>
        Open(await DownloadAsync(api, orderId, ticket));

    /// <summary>Télécharge puis ouvre la facture normalisée de la commande.</summary>
    public static async Task<string> OpenInvoiceAsync(PressingApiClient api, int orderId, string ticket) =>
        Open(await SaveAsync(api.GetInvoicePdfAsync(orderId), "facture", ticket));

    private static async Task<string> SaveAsync(Task<byte[]> download, string kind, string ticket)
    {
        byte[] pdf = await download;
        if (pdf.Length < 100 || pdf[0] != (byte)'%' || pdf[1] != (byte)'P')
        {
            throw new InvalidOperationException("Le serveur n'a pas renvoyé un document PDF valide.");
        }

        string safe = string.Concat(ticket.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
        string path = Path.Combine(Path.GetTempPath(), $"{kind}-{safe}.pdf");
        await File.WriteAllBytesAsync(path, pdf);
        return path;
    }

    private static string Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Le document a été enregistré ({path}) mais ne peut pas être ouvert : {ex.Message}");
        }

        return path;
    }
}
