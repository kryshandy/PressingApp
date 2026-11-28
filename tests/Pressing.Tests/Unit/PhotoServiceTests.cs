using Pressing.Core.Options;
using Pressing.Core.Services;

namespace Pressing.Tests.Unit;

public class PhotoServiceTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] Webp = [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBP"u8, .. "VP8 "u8];

    [Fact]
    public void Signatures_reconnues_par_les_octets()
    {
        Assert.Equal(("image/jpeg", ".jpg"), PhotoSignature.Detect(Jpeg));
        Assert.Equal(("image/png", ".png"), PhotoSignature.Detect(Png));
        Assert.Equal(("image/webp", ".webp"), PhotoSignature.Detect(Webp));
    }

    [Theory]
    [InlineData("GIF89a-contenu")]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("MZ-un-executable-renomme-en.jpg")]
    [InlineData("RIFF....WAVEfmt ")]
    [InlineData("")]
    public void Autres_formats_refuses_meme_avec_une_extension_d_image(string content) =>
        Assert.Null(PhotoSignature.Detect(System.Text.Encoding.ASCII.GetBytes(content)));

    [Fact]
    public void Signature_tronquee_refusee()
    {
        Assert.Null(PhotoSignature.Detect(Jpeg.AsSpan(0, 2)));
        Assert.Null(PhotoSignature.Detect(Png.AsSpan(0, 7)));
        Assert.Null(PhotoSignature.Detect(Webp.AsSpan(0, 11)));
    }

    private static PhotoService Service(string root) =>
        new(null!, new PhotoOptions { RootPath = root }, null!);

    [Fact]
    public void Chemin_construit_seulement_a_partir_d_un_nom_genere()
    {
        string root = Path.Combine(Path.GetTempPath(), "photos-" + Guid.NewGuid().ToString("N"));
        PhotoService service = Service(root);

        string name = Guid.NewGuid().ToString("N") + ".jpg";
        string path = service.ResolvePath(name);
        Assert.Equal(Path.GetFullPath(Path.Combine(root, name)), path);
        Assert.StartsWith(Path.GetFullPath(root), path);
    }

    [Theory]
    [InlineData("../secret.jpg")]
    [InlineData("..\\..\\windows\\system.ini")]
    [InlineData("sous/dossier.jpg")]
    [InlineData("C:\\Windows\\win.jpg")]
    [InlineData("/etc/passwd")]
    [InlineData("0123456789abcdef0123456789abcdef.exe")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF.jpg")]
    [InlineData("0123456789abcdef.jpg")]
    [InlineData("0123456789abcdef0123456789abcdef.jpg ")]
    [InlineData("")]
    public void Nom_non_genere_refuse(string name)
    {
        PhotoService service = Service(Path.Combine(Path.GetTempPath(), "photos-x"));
        Assert.Throws<InvalidOperationException>(() => service.ResolvePath(name));
    }
}
