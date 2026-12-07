using System.Security.Cryptography;
using Pressing.Core.Licensing;

namespace Pressing.Tests.Unit;

/// <summary>Licence : signature, falsification, code d'installation et calcul des états (essai, active, grâce, restreint).</summary>
public class LicenseTests
{
    internal static (string PrivatePem, string PublicPem) NewKeys()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    }

    private const string Code = "7KQ2-M9XD-4TPA-R3VW";
    private static readonly DateOnly Today = new(2026, 12, 2);

    private static LicensePayload Pro(DateOnly? expires = null, string? installation = Code) =>
        new("PE-TEST-1", "Pressing La Rosée", LicenseEditions.Pro, 3, LicenseEditions.DefaultFeatures(LicenseEditions.Pro),
            new DateOnly(2026, 1, 1), expires, installation);

    [Fact]
    public void Licence_signee_puis_verifiee_a_l_identique()
    {
        var (priv, pub) = NewKeys();
        LicensePayload original = Pro(new DateOnly(2027, 12, 31));

        LicensePayload lue = LicenseCodec.Verify(LicenseCodec.Sign(original, priv), pub);

        Assert.Equal(original.Id, lue.Id);
        Assert.Equal(original.Customer, lue.Customer);
        Assert.Equal(original.ExpiresAt, lue.ExpiresAt);
        Assert.Equal(original.Modules, lue.Modules);
        Assert.Equal(Code, lue.Installation);
    }

    [Fact]
    public void Licence_collee_avec_espaces_et_retours_a_la_ligne_acceptee()
    {
        var (priv, pub) = NewKeys();
        string texte = LicenseCodec.Sign(Pro(), priv);
        string collee = "  " + string.Join("\n   ", texte.Chunk(40).Select(c => new string(c))) + "  ";

        Assert.Equal("PE-TEST-1", LicenseCodec.Verify(collee, pub).Id);
    }

    [Fact]
    public void Licence_modifiee_refusee()
    {
        var (priv, pub) = NewKeys();
        string texte = LicenseCodec.Sign(Pro(), priv).Replace(LicenseCodec.Header, "").Trim();
        string[] parts = texte.Split('.');
        // On remplace la charge par celle d'une licence Entreprise illimitée, en gardant l'ancienne signature.
        string fausse = LicenseCodec.Sign(Pro() with { Edition = LicenseEditions.Entreprise, Stations = 0 }, priv)
            .Replace(LicenseCodec.Header, "").Trim().Split('.')[0];

        var ex = Assert.Throws<LicenseFormatException>(() => LicenseCodec.Verify(fausse + "." + parts[1], pub));
        Assert.Contains("signature invalide", ex.Message);
    }

    [Fact]
    public void Licence_d_un_autre_editeur_refusee()
    {
        var (autrePriv, _) = NewKeys();
        var (_, pub) = NewKeys();

        Assert.Throws<LicenseFormatException>(() => LicenseCodec.Verify(LicenseCodec.Sign(Pro(), autrePriv), pub));
    }

    [Theory]
    [InlineData("")]
    [InlineData("n'importe quoi")]
    [InlineData("PRESSING-ECLAT-LICENCE-1\nabc.def")]
    public void Texte_illisible_donne_un_message_clair(string texte)
    {
        var (_, pub) = NewKeys();
        var ex = Assert.Throws<LicenseFormatException>(() => LicenseCodec.Verify(texte, pub));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void Cle_publique_livree_est_valide()
    {
        using ECDsa key = ECDsa.Create();
        key.ImportFromPem(LicenseKeys.PublicKeyPem);
        Assert.Equal(256, key.KeySize);
    }

    [Fact]
    public void Code_d_installation_stable_lisible_et_normalisable()
    {
        string a = InstallationCode.FromSeed("machine-A");
        Assert.Equal(a, InstallationCode.FromSeed("machine-A"));
        Assert.NotEqual(a, InstallationCode.FromSeed("machine-B"));
        Assert.Matches("^[2-9A-HJ-NP-Z]{4}(-[2-9A-HJ-NP-Z]{4}){3}$", a);
        Assert.Equal(a, InstallationCode.Normalize(a.ToLowerInvariant().Replace("-", " ")));
        Assert.Null(InstallationCode.Normalize("0000-1111"));
        Assert.Matches("^[2-9A-HJ-NP-Z]{4}(-[2-9A-HJ-NP-Z]{4}){3}$", InstallationCode.Compute());
    }

    [Fact]
    public void Sans_licence_essai_complet_puis_mode_restreint()
    {
        LicenseStatusDto essai = LicenseEvaluator.Evaluate(null, null, Today.AddDays(-10), Today, Code, 2);
        Assert.Equal(LicenseStates.Trial, essai.State);
        Assert.Equal(20, essai.DaysLeft);
        Assert.True(essai.CanCreate);
        Assert.Equal(LicenseFeatures.All, essai.Features);
        Assert.Equal(0, essai.MaxStations);

        LicenseStatusDto fin = LicenseEvaluator.Evaluate(null, null, Today.AddDays(-30), Today, Code, 2);
        Assert.Equal(LicenseStates.Restricted, fin.State);
        Assert.False(fin.CanCreate);
        Assert.Empty(fin.Features);
        Assert.Contains("encaissables", fin.Message);
    }

    [Fact]
    public void Licence_active_alerte_a_30_jours_puis_grace_puis_restreint()
    {
        LicenseStatusDto loin = LicenseEvaluator.Evaluate(Pro(Today.AddDays(200)), null, Today.AddDays(-400), Today, Code, 1);
        Assert.Equal(LicenseStates.Active, loin.State);
        Assert.False(loin.NeedsAttention);
        Assert.Equal(3, loin.MaxStations);
        Assert.True(loin.Has(LicenseFeatures.WhatsApp));
        Assert.False(loin.Has(LicenseFeatures.Assistant));

        LicenseStatusDto proche = LicenseEvaluator.Evaluate(Pro(Today.AddDays(10)), null, Today.AddDays(-400), Today, Code, 1);
        Assert.True(proche.NeedsAttention);
        Assert.Contains("renouveler", proche.Message);

        LicenseStatusDto grace = LicenseEvaluator.Evaluate(Pro(Today.AddDays(-5)), null, Today.AddDays(-400), Today, Code, 1);
        Assert.Equal(LicenseStates.Grace, grace.State);
        Assert.Equal(10, grace.DaysLeft);
        Assert.True(grace.CanCreate);

        LicenseStatusDto echue = LicenseEvaluator.Evaluate(Pro(Today.AddDays(-16)), null, Today.AddDays(-400), Today, Code, 1);
        Assert.Equal(LicenseStates.Restricted, echue.State);
        Assert.False(echue.CanCreate);
    }

    [Fact]
    public void Licence_perpetuelle_toujours_active()
    {
        LicenseStatusDto s = LicenseEvaluator.Evaluate(Pro(expires: null), null, Today.AddDays(-4000), Today, Code, 0);
        Assert.Equal(LicenseStates.Active, s.State);
        Assert.Null(s.ExpiresAt);
        Assert.Contains("perpétuelle", s.Message);
    }

    [Fact]
    public void Licence_d_une_autre_machine_ignoree_avec_explication()
    {
        LicenseStatusDto s = LicenseEvaluator.Evaluate(Pro(installation: "ABCD-EFGH-JKLM-NPQR"), null, Today.AddDays(-2), Today, Code, 0);
        Assert.Equal(LicenseStates.Trial, s.State);
        Assert.Contains("autre installation", s.Problem);
        Assert.Contains(Code, s.Problem);
    }

    [Fact]
    public void Licence_non_liee_acceptee_partout()
    {
        LicenseStatusDto s = LicenseEvaluator.Evaluate(Pro(Today.AddDays(90), installation: null), null, Today, Today, Code, 0);
        Assert.Equal(LicenseStates.Active, s.State);
    }

    [Fact]
    public void Liste_de_revocation_compilee_et_lue()
    {
        // La liste livrée ne contient aucune licence vendue par erreur ; elle est bien embarquée et lisible.
        Assert.NotNull(LicenseRevocations.All);
        Assert.False(LicenseRevocations.IsRevoked("PE-TEST-1"));
        Assert.False(LicenseRevocations.IsRevoked(null));
    }

    [Theory]
    [InlineData(LicenseFeatures.Portal, "Pro")]
    [InlineData(LicenseFeatures.WhatsApp, "Pro")]
    [InlineData(LicenseFeatures.Assistant, "Entreprise")]
    public void Edition_minimale_par_module(string feature, string edition) =>
        Assert.Equal(edition, LicenseEditions.MinimumFor(feature));
}
