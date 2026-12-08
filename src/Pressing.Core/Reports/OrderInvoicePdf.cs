using System.Globalization;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Pressing.Core.Reports;

/// <summary>
/// Facture normalisée d'une commande (A4) : numéro continu, identité fiscale de l'émetteur (raison sociale, NIU, RCCM),
/// client ou compte entreprise destinataire, lignes d'articles, total TTC ventilé HT / TVA, règlements et mentions légales.
/// </summary>
public static class OrderInvoicePdf
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    static OrderInvoicePdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Generate(Order order, ShopInfo shop, LegalIdentity legal, CorporateAccount? account = null)
    {
        if (order.InvoiceNumber is null) throw new InvalidOperationException("La commande n'a pas encore de numéro de facture.");
        List<OrderItem> lines = order.Items.Where(i => i.Status != ItemStatus.Cancelled).ToList();
        decimal itemsTotal = lines.Sum(i => i.LineTotal);
        decimal discounts = Math.Max(0, itemsTotal + order.DeliveryFee - order.Total);
        VatBreakdown vat = VatBreakdown.FromTtc(order.Total, legal.VatRate);
        decimal paid = ReceiptService.NetPaid(order);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(style => style.FontSize(9).FontColor(Colors.Grey.Darken4));

                page.Header().Element(h => Header(h, order, shop));
                page.Content().PaddingVertical(14).Column(column =>
                {
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("ÉMETTEUR").FontSize(7).Bold().FontColor(Colors.Grey.Medium);
                            c.Item().Text(string.IsNullOrWhiteSpace(shop.LegalName) ? shop.Name : shop.LegalName).Bold();
                            c.Item().Text($"{shop.Address}, {shop.City}");
                            c.Item().Text($"{shop.Phone} · {shop.Email}");
                            if (!string.IsNullOrWhiteSpace(legal.TaxId)) c.Item().Text($"NIU / compte contribuable : {legal.TaxId}");
                            if (!string.IsNullOrWhiteSpace(legal.TradeRegister)) c.Item().Text($"RCCM : {legal.TradeRegister}");
                        });
                        row.ConstantItem(24);
                        row.RelativeItem().Background("#f8fafc").Padding(8).Column(c =>
                        {
                            c.Item().Text("FACTURÉ À").FontSize(7).Bold().FontColor(Colors.Grey.Medium);
                            if (account is not null)
                            {
                                c.Item().Text(account.Name).Bold().FontSize(10);
                                if (!string.IsNullOrWhiteSpace(account.BillingAddress)) c.Item().Text(account.BillingAddress);
                                if (!string.IsNullOrWhiteSpace(account.TaxId)) c.Item().Text($"Identifiant fiscal : {account.TaxId}");
                                c.Item().Text($"Déposé par {order.Client?.FullName}");
                            }
                            else
                            {
                                c.Item().Text(order.Client?.FullName ?? "Client").Bold().FontSize(10);
                                if (!string.IsNullOrWhiteSpace(order.Client?.Address)) c.Item().Text(order.Client!.Address);
                                c.Item().Text(string.Join(" · ", new[] { order.Client?.Phone, order.Client?.Email }.Where(v => !string.IsNullOrWhiteSpace(v))));
                            }
                        });
                    });

                    column.Item().PaddingTop(12).Row(row =>
                    {
                        Info(row, "Date de facture", (order.InvoicedAt ?? DateTime.Today).ToString("dd/MM/yyyy", French));
                        Info(row, "Ticket", order.TicketNumber);
                        Info(row, "Dépôt du", order.CreatedAt.ToString("dd/MM/yyyy", French));
                        Info(row, "Articles", lines.Sum(i => i.Quantity).ToString(French));
                    });

                    column.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(5);
                            c.ConstantColumn(70);
                            c.ConstantColumn(80);
                            c.ConstantColumn(90);
                        });
                        table.Header(h =>
                        {
                            h.Cell().Background("#eef2ff").Padding(5).Text("Désignation").FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(5).AlignRight().Text("Quantité").FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(5).AlignRight().Text("Prix unitaire TTC").FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(5).AlignRight().Text("Montant TTC").FontSize(7.5f).Bold();
                        });

                        foreach (OrderItem item in lines)
                        {
                            string label = $"{item.Category?.Name} · {item.ServiceType.Label()}" + (item.IsExpress ? " · express" : string.Empty);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(label).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).AlignRight()
                                .Text(LinePricing.QuantityText(item.Quantity, item.BilledWeightKg)).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).AlignRight()
                                .Text(Money(item.UnitPrice, shop.Currency)).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).AlignRight()
                                .Text(Money(item.LineTotal, shop.Currency)).FontSize(8).Bold();
                        }
                    });

                    column.Item().PaddingTop(12).AlignRight().Width(260).Column(t =>
                    {
                        Total(t, "Articles", itemsTotal, shop.Currency, false);
                        if (order.DeliveryFee > 0) Total(t, "Frais de livraison", order.DeliveryFee, shop.Currency, false);
                        if (discounts > 0) Total(t, "Remises", -discounts, shop.Currency, false);
                        t.Item().PaddingTop(4).LineHorizontal(1).LineColor("#cbd5e1");
                        if (legal.SubjectToVat)
                        {
                            Total(t, "Total hors taxes", vat.Ht, shop.Currency, false);
                            Total(t, $"TVA {legal.VatRate.ToString("0.##", French)} %", vat.Vat, shop.Currency, false);
                        }

                        t.Item().PaddingTop(4).Row(r =>
                        {
                            r.RelativeItem().Text("TOTAL TTC").Bold().FontColor("#4f46e5");
                            r.ConstantItem(120).AlignRight().Text(Money(order.Total, shop.Currency)).Bold().FontSize(12).FontColor("#4f46e5");
                        });
                        Total(t, "Déjà réglé", paid, shop.Currency, false);
                        Total(t, "Reste à payer", Math.Max(0, order.Total - paid), shop.Currency, true);
                    });

                    if (!legal.SubjectToVat)
                    {
                        column.Item().PaddingTop(8).Text("TVA non applicable : prestataire non assujetti.").FontSize(7.5f).Italic()
                            .FontColor(Colors.Grey.Darken1);
                    }

                    column.Item().PaddingTop(10).Text($"Arrêtée la présente facture à la somme de {Money(order.Total, shop.Currency)} TTC.").FontSize(8.5f);

                    if (!string.IsNullOrWhiteSpace(legal.Mentions))
                    {
                        column.Item().PaddingTop(10).Background("#f8fafc").Padding(8).Text(legal.Mentions).FontSize(8);
                    }
                });
                page.Footer().Element(f => Footer(f, order, shop, legal));
            });
        }).GeneratePdf();
    }

    private static void Header(IContainer container, Order order, ShopInfo shop)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(shop.Name).FontSize(22).Bold().FontColor("#312e81");
                    left.Item().Text(shop.Slogan).FontSize(8).FontColor(Colors.Grey.Medium);
                });
                row.ConstantItem(220).Column(right =>
                {
                    right.Item().AlignRight().Text("FACTURE").FontSize(10).Bold().FontColor("#4f46e5");
                    right.Item().AlignRight().Text(order.InvoiceNumber!).FontSize(16).Bold();
                    bool paid = order.Total - ReceiptService.NetPaid(order) <= 0.005m;
                    right.Item().AlignRight().Text(paid ? "ACQUITTÉE" : "À RÉGLER").FontSize(9).Bold()
                        .FontColor(paid ? "#15803d" : "#b45309");
                });
            });
            column.Item().PaddingTop(8).LineHorizontal(1).LineColor("#c7d2fe");
        });
    }

    private static void Footer(IContainer container, Order order, ShopInfo shop, LegalIdentity legal)
    {
        container.Column(column =>
        {
            string identity = string.Join(" · ", new[]
            {
                string.IsNullOrWhiteSpace(shop.LegalName) ? shop.Name : shop.LegalName,
                string.IsNullOrWhiteSpace(legal.TaxId) ? null : "NIU " + legal.TaxId,
                string.IsNullOrWhiteSpace(legal.TradeRegister) ? null : "RCCM " + legal.TradeRegister
            }.Where(v => v is not null));
            column.Item().AlignCenter().Text(identity).FontSize(7).FontColor(Colors.Grey.Medium);
            column.Item().PaddingTop(4).AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(6.5f).FontColor(Colors.Grey.Medium));
                text.Span($"Facture {order.InvoiceNumber} · page ");
                text.CurrentPageNumber();
                text.Span(" / ");
                text.TotalPages();
            });
        });
    }

    private static void Info(RowDescriptor row, string label, string value)
    {
        row.RelativeItem().Column(c =>
        {
            c.Item().Text(label.ToUpper(French)).FontSize(7).Bold().FontColor(Colors.Grey.Medium);
            c.Item().Text(value).Bold();
        });
    }

    private static void Total(ColumnDescriptor column, string label, decimal value, string currency, bool bold)
    {
        column.Item().Row(r =>
        {
            var left = r.RelativeItem().Text(label);
            var right = r.ConstantItem(120).AlignRight().Text(Money(value, currency));
            if (bold)
            {
                left.Bold();
                right.Bold();
            }
        });
    }

    private static string Money(decimal value, string currency) => value.ToString("N0", French) + " " + currency;
}
