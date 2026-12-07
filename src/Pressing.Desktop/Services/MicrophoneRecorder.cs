using System.Runtime.InteropServices;
using System.Text;

namespace Pressing.Desktop.Services;

/// <summary>
/// Enregistrement du micro en WAV 16 kHz mono 16 bits (format attendu par Whisper) avec l'interface multimédia de
/// Windows (MCI, winmm.dll) : aucune dépendance à installer. Le fichier temporaire est supprimé après lecture.
/// </summary>
public sealed class MicrophoneRecorder : IDisposable
{
    private const string Alias = "pressing_voix";
    private string? _path;

    public bool IsRecording { get; private set; }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? returnValue, int returnLength, IntPtr callback);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool mciGetErrorString(int error, StringBuilder text, int length);

    /// <summary>Démarre l'enregistrement ; lève <see cref="InvalidOperationException"/> si aucun micro n'est disponible.</summary>
    public void Start()
    {
        if (IsRecording) return;
        Send($"close {Alias}", ignoreErrors: true);
        Send($"open new type waveaudio alias {Alias}");
        Send($"set {Alias} bitspersample 16 channels 1 samplespersec 16000 bytespersec 32000 alignment 2");
        Send($"record {Alias}");
        IsRecording = true;
    }

    /// <summary>Arrête et renvoie le WAV enregistré (vide si rien n'a été capté).</summary>
    public byte[] Stop()
    {
        if (!IsRecording) return [];
        IsRecording = false;
        _path = Path.Combine(Path.GetTempPath(), "pressing-voix-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            Send($"stop {Alias}");
            Send($"save {Alias} \"{_path}\"");
            return File.Exists(_path) ? File.ReadAllBytes(_path) : [];
        }
        finally
        {
            Send($"close {Alias}", ignoreErrors: true);
            TryDelete();
        }
    }

    public void Dispose()
    {
        if (IsRecording) Send($"close {Alias}", ignoreErrors: true);
        IsRecording = false;
        TryDelete();
    }

    private void TryDelete()
    {
        try
        {
            if (_path is not null && File.Exists(_path)) File.Delete(_path);
        }
        catch (IOException)
        {
            // Fichier temporaire : nettoyé par Windows.
        }
    }

    private static void Send(string command, bool ignoreErrors = false)
    {
        int error = mciSendString(command, null, 0, IntPtr.Zero);
        if (error == 0 || ignoreErrors) return;
        var text = new StringBuilder(256);
        mciGetErrorString(error, text, text.Capacity);
        throw new InvalidOperationException("Micro indisponible : " + (text.Length > 0 ? text.ToString() : $"erreur {error}") +
                                            ". Vérifiez qu'un micro est branché et autorisé (Paramètres Windows → Confidentialité → Microphone).");
    }
}
