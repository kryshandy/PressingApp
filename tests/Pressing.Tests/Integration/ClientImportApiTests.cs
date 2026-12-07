using System.Net;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>Import de clients CSV (Excel) : simulation sans écriture, doublons ignorés, erreurs par ligne, droits.</summary>
[Collection("Api")]
public class ClientImportApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ClientImportApiTests(ApiFactory factory) => _factory = factory;

    private static string Csv(string suffix) =>
        "﻿Prénom;Nom;Téléphone;E-mail;Quartier;Remarques\r\n" +
        $"Awa;Kamga;+237 699 {suffix} 01;awa.{suffix}@example.com;Bonapriso;\"Préfère le pliage, \"\"pas de cintre\"\"\"\r\n" +
        $"Paul;Etoa;699 {suffix} 02;;Akwa;\r\n" +
        $"Doublon;Fichier;+237699{suffix}01;;;\r\n" +
        ";SansPrénom;699000000;;;\r\n" +
        "Sans;Téléphone;;;;\r\n" +
        ";;;;;\r\n";

    [Fact]
    public async Task Simulation_puis_import_reel_avec_doublons_et_erreurs_par_ligne()
    {
        PressingApiClient manager = await _factory.ManagerAsync();
        string suffix = Random.Shared.Next(100, 999).ToString();

        ClientImportResultDto simulation = (await manager.ImportClientsAsync(Csv(suffix), dryRun: true))!;
        Assert.True(simulation.DryRun);
        Assert.Equal(2, simulation.Created);
        Assert.Equal(1, simulation.Duplicates);
        Assert.Equal(2, simulation.Errors);
        Assert.Contains(simulation.Lines, l => l.Line == 5 && l.Message == "prénom manquant");
        Assert.Empty((await manager.LookupClientsAsync($"699 {suffix} 02"))!);   // rien d'écrit

        ClientImportResultDto import = (await manager.ImportClientsAsync(Csv(suffix), dryRun: false))!;
        Assert.Equal(2, import.Created);

        ClientDto awa = Assert.Single((await manager.LookupClientsAsync($"awa.{suffix}@example.com"))!, c => c.Email == $"awa.{suffix}@example.com");
        Assert.Equal("Kamga", awa.LastName);
        Assert.Equal("Préfère le pliage, \"pas de cintre\"", awa.Notes);

        // Réimport : tout est doublon, rien n'est créé deux fois.
        ClientImportResultDto again = (await manager.ImportClientsAsync(Csv(suffix), dryRun: false))!;
        Assert.Equal(0, again.Created);
        Assert.Equal(3, again.Duplicates);
    }

    [Fact]
    public async Task Separateur_virgule_et_nom_complet_reconnus()
    {
        PressingApiClient manager = await _factory.ManagerAsync();
        string n = Random.Shared.Next(1000, 9999).ToString();
        string csv = $"Name,Phone,Email\nJean Claude Mballa,+237 677 00 {n[..2]} {n[2..]},\n";

        ClientImportResultDto result = (await manager.ImportClientsAsync(csv, dryRun: false))!;

        Assert.Equal(1, result.Created);
        ClientDto client = Assert.Single((await manager.LookupClientsAsync($"677 00 {n[..2]} {n[2..]}"))!, c => c.FirstName == "Jean");
        Assert.Equal("Jean", client.FirstName);
        Assert.Equal("Claude Mballa", client.LastName);
    }

    [Fact]
    public async Task Fichier_sans_colonnes_utiles_explique_et_caissier_refuse()
    {
        PressingApiClient manager = await _factory.ManagerAsync();
        var colonnes = await Assert.ThrowsAsync<ApiException>(() => manager.ImportClientsAsync("Ville;Code\nDouala;1\n", true));
        Assert.Equal(HttpStatusCode.BadRequest, colonnes.StatusCode);
        Assert.Contains("Téléphone", colonnes.Message);

        var caissier = await Assert.ThrowsAsync<ApiException>(async () =>
            await (await _factory.CashierAsync()).ImportClientsAsync("Prénom;Téléphone\nA;699000001\n", true));
        Assert.Equal(HttpStatusCode.Forbidden, caissier.StatusCode);
    }
}
