namespace Pressing.Core.Options;

/// <summary>Stockage des photos d'articles (variable PRESSING_PHOTOS_PATH ; défaut : dossier « Photos » à côté de la base).</summary>
public sealed class PhotoOptions
{
    public const long DefaultMaxBytes = 5L * 1024 * 1024;
    public const int DefaultMaxPerItem = 10;

    public string RootPath { get; set; } = string.Empty;

    public long MaxBytes { get; set; } = DefaultMaxBytes;

    public int MaxPerItem { get; set; } = DefaultMaxPerItem;
}
