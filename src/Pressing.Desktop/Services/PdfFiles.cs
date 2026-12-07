using System.Diagnostics;

namespace Pressing.Desktop.Services;

/// <summary>Enregistre un PDF renvoyé par l'API dans le dossier temporaire puis l'ouvre avec le lecteur par défaut.</summary>
public static class PdfFiles
{
    public static async Task<string> OpenAsync(byte[] pdf, string fileName)
    {
        if (pdf.Length < 100 || pdf[0] != (byte)'%' || pdf[1] != (byte)'P')
        {
            throw new InvalidOperationException("Le serveur n'a pas renvoyé un PDF valide.");
        }

        string safe = string.Concat(fileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        string path = Path.Combine(Path.GetTempPath(), safe);
        await File.WriteAllBytesAsync(path, pdf);
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Le PDF a été enregistré ({path}) mais ne peut pas être ouvert : {ex.Message}");
        }

        return path;
    }
}
