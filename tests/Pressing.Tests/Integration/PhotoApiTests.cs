using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>Photos de l'état des articles : formats, taille, nombre, droits, cloisonnement client, suppression.</summary>
[Collection("Api")]
public class PhotoApiTests : IClassFixture<ApiFactory>
{
    private const string Awa = "+225 07 11 22 33 44";
    private const string Koffi = "+225 05 22 33 44 55";
    private static int _counter = 800;

    private readonly ApiFactory _factory;

    public PhotoApiTests(ApiFactory factory) => _factory = factory;

    private static byte[] Jpeg(int size = 2048)
    {
        byte[] bytes = new byte[size];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private async Task<(int OrderId, int ItemId, string Ticket)> OrderWithItemAsync(string portalIdentifier)
    {
        int clientId = (await (await _factory.PortalClientAsync(portalIdentifier)).GetProfileAsync())!.Id;
        int n = Interlocked.Increment(ref _counter);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        var order = new Order
        {
            TicketNumber = $"PRESS-2026-8{n:0000}",
            ClientId = clientId,
            DueDate = DateTime.Today,
            Total = 3000,
            Items = { new OrderItem { CategoryId = db.Categories.First().Id, Quantity = 1, UnitPrice = 3000 } }
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return (order.Id, order.Items.Single().Id, order.TicketNumber);
    }

    private static async Task<int> StatusOfAsync(Func<Task> action) =>
        (int)(await Assert.ThrowsAsync<ApiException>(action)).StatusCode;

    [Fact]
    public async Task Ajout_liste_lecture_et_compteur_sur_la_commande()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();

        ItemPhotoDto photo = (await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "ma-photo.jpg", "  tache de vin  "))!;
        Assert.Equal("image/jpeg", photo.ContentType);
        Assert.Equal("tache de vin", photo.Caption);
        Assert.Equal(2048, photo.SizeBytes);
        Assert.False(string.IsNullOrWhiteSpace(photo.TakenByName));
        await cashier.UploadItemPhotoAsync(orderId, itemId, Png(), "autre.png");

        List<ItemPhotoDto> list = (await cashier.GetItemPhotosAsync(orderId, itemId))!;
        Assert.Equal(2, list.Count);
        Assert.Equal("image/png", list[1].ContentType);
        Assert.Equal(2, (await cashier.GetOrderPhotosAsync(orderId))!.Count);

        PhotoContent content = await cashier.GetPhotoAsync(photo.Id);
        Assert.Equal("image/jpeg", content.ContentType);
        Assert.Equal(Jpeg(), content.Bytes);

        OrderDto order = (await cashier.GetOrderAsync(orderId))!;
        Assert.Equal(2, order.Items.Single().PhotoCount);
        Assert.True((await cashier.GetReceiptPdfAsync(orderId)).Length > 100);
    }

    [Fact]
    public async Task Nom_fourni_ignore_le_fichier_porte_un_nom_genere()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();

        await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "..\\..\\evil.jpg");

        string[] files = Directory.GetFiles(_factory.PhotosPath);
        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.Matches(new Regex("^[0-9a-f]{32}\\.(jpg|png|webp)$"), Path.GetFileName(f)));
        Assert.DoesNotContain(files, f => f.Contains("evil", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Format_verifie_par_la_signature_et_non_par_l_extension()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();

        Assert.Equal(400, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderId, itemId,
            System.Text.Encoding.ASCII.GetBytes("<script>alert(1)</script>"), "photo.jpg")));
        Assert.Equal(400, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderId, itemId,
            System.Text.Encoding.ASCII.GetBytes("GIF89a......"), "photo.png")));
        Assert.Equal(400, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderId, itemId, [], "vide.jpg")));
        Assert.Empty((await cashier.GetItemPhotosAsync(orderId, itemId))!);

        // Un vrai PNG enregistré sous une extension trompeuse est accepté (c'est la signature qui compte).
        ItemPhotoDto ok = (await cashier.UploadItemPhotoAsync(orderId, itemId, Png(), "photo.txt"))!;
        Assert.Equal("image/png", ok.ContentType);
    }

    [Fact]
    public async Task Taille_maximale_5_Mo()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();

        Assert.NotNull(await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(5 * 1024 * 1024), "limite.jpg"));
        ApiException tooBig = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(5 * 1024 * 1024 + 1), "trop.jpg"));
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.StatusCode);
        Assert.Contains("5 Mo", tooBig.Message);
        Assert.Single((await cashier.GetItemPhotosAsync(orderId, itemId))!);
    }

    [Fact]
    public async Task Dix_photos_par_article_au_maximum()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();

        for (int i = 0; i < 10; i++)
            await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(100 + i), $"p{i}.jpg");

        ApiException eleventh = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "onzieme.jpg"));
        Assert.Equal(HttpStatusCode.BadRequest, eleventh.StatusCode);
        Assert.Equal(10, (await cashier.GetItemPhotosAsync(orderId, itemId))!.Count);
    }

    [Fact]
    public async Task Article_d_une_autre_commande_ou_inconnu_donne_404_et_legende_trop_longue_400()
    {
        (int orderA, int itemA, _) = await OrderWithItemAsync(Awa);
        (int orderB, _, _) = await OrderWithItemAsync(Koffi);
        PressingApiClient cashier = await _factory.CashierAsync();

        Assert.Equal(404, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderB, itemA, Jpeg(), "x.jpg")));
        Assert.Equal(404, await StatusOfAsync(() => cashier.GetItemPhotosAsync(orderB, itemA)));
        Assert.Equal(404, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderA, 99999, Jpeg(), "x.jpg")));
        Assert.Equal(400, await StatusOfAsync(() => cashier.UploadItemPhotoAsync(orderA, itemA, Jpeg(), "x.jpg", new string('a', 201))));
        Assert.Equal(404, await StatusOfAsync(() => cashier.GetPhotoAsync(99999)));
    }

    [Fact]
    public async Task Le_client_ne_voit_que_les_photos_de_ses_commandes()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();
        ItemPhotoDto photo = (await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "x.jpg", "accroc manche"))!;

        PressingApiClient awa = await _factory.PortalClientAsync(Awa);
        PressingApiClient koffi = await _factory.PortalClientAsync(Koffi);

        List<ItemPhotoDto> own = (await awa.GetPortalOrderPhotosAsync(orderId))!;
        Assert.Equal("accroc manche", Assert.Single(own).Caption);
        PhotoContent content = (await awa.GetPortalPhotoAsync(photo.Id))!;
        Assert.Equal("image/jpeg", content.ContentType);
        Assert.Equal(1, (await awa.GetPortalOrderAsync(orderId))!.Items.Single().PhotoCount);

        Assert.Null(await koffi.GetPortalOrderPhotosAsync(orderId));
        Assert.Null(await koffi.GetPortalPhotoAsync(photo.Id));
    }

    [Fact]
    public async Task Droits_401_et_403()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();
        ItemPhotoDto photo = (await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "x.jpg"))!;
        PressingApiClient anonymous = _factory.NewApiClient();
        PressingApiClient awa = await _factory.PortalClientAsync(Awa);

        Assert.Equal(401, await StatusOfAsync(() => anonymous.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "x.jpg")));
        Assert.Equal(401, await StatusOfAsync(() => anonymous.GetPhotoAsync(photo.Id)));
        Assert.Equal(401, await StatusOfAsync(() => anonymous.DeletePhotoAsync(photo.Id)));
        Assert.Equal(401, await StatusOfAsync(() => anonymous.GetPortalPhotoAsync(photo.Id)));

        // Un client ne peut ni ajouter, ni lire par les routes du personnel, ni supprimer.
        Assert.Equal(403, await StatusOfAsync(() => awa.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "x.jpg")));
        Assert.Equal(403, await StatusOfAsync(() => awa.GetPhotoAsync(photo.Id)));
        Assert.Equal(403, await StatusOfAsync(() => awa.GetItemPhotosAsync(orderId, itemId)));
        Assert.Equal(403, await StatusOfAsync(() => awa.DeletePhotoAsync(photo.Id)));
        // Un caissier ne peut pas supprimer ; il peut utiliser les routes du personnel.
        Assert.Equal(403, await StatusOfAsync(() => cashier.DeletePhotoAsync(photo.Id)));
        // Le personnel n'a pas accès aux routes du portail.
        Assert.Equal(403, await StatusOfAsync(() => cashier.GetPortalPhotoAsync(photo.Id)));
    }

    [Fact]
    public async Task Suppression_par_un_responsable_efface_la_ligne_et_le_fichier()
    {
        (int orderId, int itemId, _) = await OrderWithItemAsync(Awa);
        PressingApiClient cashier = await _factory.CashierAsync();
        PressingApiClient manager = await _factory.ManagerAsync();
        ItemPhotoDto photo = (await cashier.UploadItemPhotoAsync(orderId, itemId, Jpeg(), "x.jpg"))!;

        string stored;
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
            stored = (await db.ItemPhotos.AsNoTracking().SingleAsync(p => p.Id == photo.Id)).StoredFileName;
        }

        string path = Path.Combine(_factory.PhotosPath, stored);
        Assert.True(File.Exists(path));

        await manager.DeletePhotoAsync(photo.Id);

        Assert.False(File.Exists(path));
        Assert.Empty((await cashier.GetItemPhotosAsync(orderId, itemId))!);
        Assert.Equal(404, await StatusOfAsync(() => cashier.GetPhotoAsync(photo.Id)));
        Assert.Equal(404, await StatusOfAsync(() => manager.DeletePhotoAsync(photo.Id)));
        Assert.Equal(0, (await cashier.GetOrderAsync(orderId))!.Items.Single().PhotoCount);
    }
}
