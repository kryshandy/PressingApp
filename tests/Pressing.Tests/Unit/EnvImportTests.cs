using Pressing.Core.Hosting;

namespace Pressing.Tests.Unit;

/// <summary>Import du .env du serveur : uniquement avec de faux fichiers de test (valeurs fictives).</summary>
public class EnvImportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pressing-env-" + Guid.NewGuid().ToString("N"));

    public EnvImportTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private string Write(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string Install()
    {
        string dir = Path.Combine(_dir, "install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Fichier_valide_est_copie_tel_quel()
    {
        string source = Write("source.env", "# test\nPRESSING_ADMIN_PASSWORD=valeur-fictive-1\nCAMERPAY_API_TOKEN=\"jeton-fictif\"\n");
        string install = Install();

        EnvImportResult result = EnvImport.Import(source, install);

        Assert.True(result.Ok);
        Assert.Equal(File.ReadAllText(source), File.ReadAllText(Path.Combine(install, ".env")));
        Assert.Empty(Directory.GetFiles(install, "*.tmp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("# seulement un commentaire\n")]
    [InlineData("ceci n'est pas un fichier de configuration\n")]
    [InlineData("PRESSING_ADMIN_PASSWORD=ok\nligne sans egal\n")]
    [InlineData("AUTRE_VARIABLE=1\nEXEMPLE=2\n")]
    [InlineData("=sans-cle\n")]
    public void Fichier_invalide_est_refuse_sans_rien_copier(string content)
    {
        string source = Write("mauvais.env", content);
        string install = Install();

        EnvImportResult result = EnvImport.Import(source, install);

        Assert.False(result.Ok);
        Assert.False(File.Exists(Path.Combine(install, ".env")));
    }

    [Fact]
    public void Fichier_binaire_absent_ou_trop_gros_est_refuse()
    {
        string binary = Path.Combine(_dir, "bin.env");
        File.WriteAllBytes(binary, new byte[] { 0x4D, 0x5A, 0x00, 0x01 });
        Assert.NotNull(EnvImport.Validate(binary));
        Assert.NotNull(EnvImport.Validate(Path.Combine(_dir, "absent.env")));
        Assert.NotNull(EnvImport.Validate(null));

        string big = Write("gros.env", "PRESSING_X=" + new string('a', EnvImport.MaxBytes + 10));
        Assert.NotNull(EnvImport.Validate(big));
    }

    [Fact]
    public void Un_env_existant_n_est_jamais_ecrase()
    {
        string install = Install();
        string existing = Path.Combine(install, ".env");
        File.WriteAllText(existing, "PRESSING_ADMIN_PASSWORD=ancien-fictif\n");
        string source = Write("nouveau.env", "PRESSING_ADMIN_PASSWORD=nouveau-fictif\n");

        EnvImportResult result = EnvImport.Import(source, install);

        Assert.False(result.Ok);
        Assert.Equal("PRESSING_ADMIN_PASSWORD=ancien-fictif\n", File.ReadAllText(existing));
    }

    [Fact]
    public void Les_messages_ne_contiennent_jamais_de_valeur()
    {
        string source = Write("secret.env", "PRESSING_ADMIN_PASSWORD=SecretFictif123\nmauvaise ligne SecretFictif123\n");
        string? error = EnvImport.Validate(source);
        Assert.NotNull(error);
        Assert.DoesNotContain("SecretFictif123", error);

        string install = Install();
        File.WriteAllText(Path.Combine(install, ".env"), "X=1\n");
        string good = Write("bon.env", "PRESSING_ADMIN_PASSWORD=SecretFictif123\n");
        Assert.DoesNotContain("SecretFictif123", EnvImport.Import(good, install).Message);
    }
}
