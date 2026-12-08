using System.Globalization;
using Pressing.Core.Dtos;
using Pressing.Core.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Pressing.Core.Reports;

/// <summary>
/// Feuille de tournée (A4 paysage) : une page par livreur, missions par créneau puis ordre de passage, avec
/// adresse, repère, téléphone, ticket, somme à encaisser et une case de signature (preuve de remise papier).
/// </summary>
public static class DeliveryRunSheetPdf
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    static DeliveryRunSheetPdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Generate(DateTime date, IReadOnlyList<DeliveryMissionDto> missions, ShopInfo shop)
    {
        const string unassigned = "Sans livreur attribué";
        List<(string Courier, List<DeliveryMissionDto> Items)> pages = missions
            .GroupBy(m => m.CourierName ?? unassigned)
            .OrderBy(g => g.Key == unassigned).ThenBy(g => g.Key)
            .Select(g => (g.Key, g.ToList()))
            .ToList();
        if (pages.Count == 0) pages.Add(("Aucune mission ce jour", []));

        return Document.Create(container =>
        {
            foreach ((string courier, List<DeliveryMissionDto> list) in pages)
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(24);
                    page.DefaultTextStyle(s => s.FontSize(8.5f).FontColor(Colors.Grey.Darken4));
                    page.Header().Column(h =>
                    {
                        h.Item().Row(r =>
                        {
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text(shop.Name).FontSize(16).Bold().FontColor("#312e81");
                                c.Item().Text($"{shop.Phone} · {shop.Address}, {shop.City}").FontSize(7.5f).FontColor(Colors.Grey.Medium);
                            });
                            r.ConstantItem(280).Column(c =>
                            {
                                c.Item().AlignRight().Text("FEUILLE DE TOURNÉE").FontSize(9).Bold().FontColor("#4f46e5");
                                c.Item().AlignRight().Text(date.ToString("dddd d MMMM yyyy", French)).FontSize(13).Bold();
                                c.Item().AlignRight().Text($"Livreur : {courier} · {list.Count} mission(s) · à encaisser {Money(list.Sum(m => m.AmountToCollect), shop.Currency)}")
                                    .FontSize(8).Bold();
                            });
                        });
                        h.Item().PaddingTop(6).LineHorizontal(1).LineColor("#c7d2fe");
                    });

                    page.Content().PaddingTop(10).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(22);
                            c.ConstantColumn(62);
                            c.ConstantColumn(58);
                            c.RelativeColumn(2);
                            c.RelativeColumn(4);
                            c.ConstantColumn(78);
                            c.ConstantColumn(70);
                            c.ConstantColumn(120);
                        });
                        t.Header(h =>
                        {
                            foreach (string title in new[] { "#", "Créneau", "Type", "Client", "Adresse et repère", "Ticket" })
                                h.Cell().Background("#eef2ff").Padding(4).Text(title).FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(4).AlignRight().Text("À encaisser").FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(4).Text("Reçu par / signature").FontSize(7.5f).Bold();
                        });

                        int n = 0;
                        foreach (DeliveryMissionDto m in list)
                        {
                            n++;
                            string slot = m.Slot switch { Pressing.Core.DeliverySlot.Morning => "Matin", Pressing.Core.DeliverySlot.Afternoon => "Après-midi", _ => "Soir" };
                            Cell(t).Text(n.ToString(French)).Bold();
                            Cell(t).Text(slot);
                            Cell(t).Text(m.KindLabel).Bold().FontColor(m.Kind == Pressing.Core.DeliveryKind.Delivery ? "#15803d" : "#b45309");
                            Cell(t).Column(c =>
                            {
                                c.Item().Text(m.ClientName).Bold();
                                c.Item().Text(m.ContactPhone).FontSize(7.5f);
                            });
                            Cell(t).Column(c =>
                            {
                                c.Item().Text(m.Address);
                                if (!string.IsNullOrWhiteSpace(m.Landmark)) c.Item().Text($"Repère : {m.Landmark}").FontSize(7.5f).Italic();
                                if (!string.IsNullOrWhiteSpace(m.ZoneName)) c.Item().Text($"Zone : {m.ZoneName}").FontSize(7).FontColor(Colors.Grey.Darken1);
                                if (!string.IsNullOrWhiteSpace(m.Notes)) c.Item().Text(m.Notes).FontSize(7).FontColor(Colors.Grey.Darken1);
                            });
                            Cell(t).Text(m.TicketNumber ?? "—").FontSize(7.5f);
                            Cell(t).AlignRight().Text(m.AmountToCollect > 0 ? Money(m.AmountToCollect, shop.Currency) : "—").Bold();
                            Cell(t).Height(30).Text(string.Empty);
                        }
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.DefaultTextStyle(s => s.FontSize(6.5f).FontColor(Colors.Grey.Medium));
                        text.Span($"Éditée le {DateTime.Now:dd/MM/yyyy HH:mm} · page ");
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });
                });
            }
        }).GeneratePdf();
    }

    private static IContainer Cell(TableDescriptor table) =>
        table.Cell().BorderBottom(1).BorderColor("#e2e8f0").PaddingVertical(5).PaddingHorizontal(4);

    private static string Money(decimal value, string currency) => value.ToString("N0", French) + " " + currency;
}
