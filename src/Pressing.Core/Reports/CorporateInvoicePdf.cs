using System.Globalization;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Pressing.Core.Reports;

/// <summary>
/// Facture groupée d'un compte entreprise (A4) : coordonnées des deux parties, une ligne par dépôt
/// (ticket, date, déposant, détail des articles), total facturé, reste à payer et échéance.
/// </summary>
public static class CorporateInvoicePdf
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    static CorporateInvoicePdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Generate(CorporateInvoice invoice, CorporateAccount account, IReadOnlyList<Order> orders, ShopInfo shop)
    {
        List<Order> billed = orders.Where(o => o.Status != OrderStatus.Cancelled).OrderBy(o => o.CreatedAt).ToList();
        decimal balance = invoice.Status == CorporateInvoiceStatus.Cancelled ? 0 : billed.Sum(o => Math.Max(0, o.Balance));

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(style => style.FontSize(9).FontColor(Colors.Grey.Darken4));

                page.Header().Element(h => Header(h, invoice, shop));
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
                        });
                        row.ConstantItem(24);
                        row.RelativeItem().Background("#f8fafc").Padding(8).Column(c =>
                        {
                            c.Item().Text("FACTURÉ À").FontSize(7).Bold().FontColor(Colors.Grey.Medium);
                            c.Item().Text(account.Name).Bold().FontSize(10);
                            if (!string.IsNullOrWhiteSpace(account.ContactName)) c.Item().Text($"À l'attention de {account.ContactName}");
                            if (!string.IsNullOrWhiteSpace(account.BillingAddress)) c.Item().Text(account.BillingAddress);
                            if (!string.IsNullOrWhiteSpace(account.Phone) || !string.IsNullOrWhiteSpace(account.Email))
                                c.Item().Text(string.Join(" · ", new[] { account.Phone, account.Email }.Where(v => !string.IsNullOrWhiteSpace(v))));
                            if (!string.IsNullOrWhiteSpace(account.TaxId)) c.Item().Text($"Identifiant fiscal : {account.TaxId}");
                        });
                    });

                    column.Item().PaddingTop(12).Row(row =>
                    {
                        Info(row, "Période", $"du {invoice.PeriodStart:dd/MM/yyyy} au {invoice.PeriodEnd:dd/MM/yyyy}");
                        Info(row, "Émise le", invoice.IssuedAt.ToString("dd/MM/yyyy", French));
                        Info(row, "Échéance", invoice.DueDate.ToString("dd/MM/yyyy", French));
                        Info(row, "Dépôts", billed.Count.ToString(French));
                    });

                    column.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(92);
                            c.ConstantColumn(62);
                            c.RelativeColumn(2);
                            c.RelativeColumn(4);
                            c.ConstantColumn(72);
                            c.ConstantColumn(72);
                        });
                        table.Header(h =>
                        {
                            foreach (string title in new[] { "Ticket", "Date", "Déposé par", "Articles" })
                                h.Cell().Background("#eef2ff").Padding(5).Text(title).FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(5).AlignRight().Text("Montant").FontSize(7.5f).Bold();
                            h.Cell().Background("#eef2ff").Padding(5).AlignRight().Text("Reste dû").FontSize(7.5f).Bold();
                        });

                        foreach (Order order in billed)
                        {
                            string items = string.Join(", ", order.Items
                                .Where(i => i.Status != ItemStatus.Cancelled)
                                .Select(i => $"{LinePricing.QuantityText(i.Quantity, i.BilledWeightKg)} {i.Category?.Name} ({i.ServiceType.Label()})"));
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(order.TicketNumber).Bold().FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(order.CreatedAt.ToString("dd/MM/yy", French)).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(order.Client?.FullName ?? "—").FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(items).FontSize(7.5f);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).AlignRight()
                                .Text(Money(order.Total, shop.Currency)).FontSize(8);
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).AlignRight()
                                .Text(Money(Math.Max(0, order.Balance), shop.Currency)).FontSize(8).Bold();
                        }
                    });

                    column.Item().PaddingTop(12).AlignRight().Width(240).Column(t =>
                    {
                        Total(t, "Total facturé", invoice.Total, shop.Currency, true);
                        Total(t, "Déjà réglé", invoice.Total - balance, shop.Currency, false);
                        t.Item().PaddingTop(4).LineHorizontal(1).LineColor("#cbd5e1");
                        t.Item().PaddingTop(4).Row(r =>
                        {
                            r.RelativeItem().Text("RESTE À PAYER").Bold().FontColor("#4f46e5");
                            r.ConstantItem(110).AlignRight().Text(Money(balance, shop.Currency)).Bold().FontSize(12).FontColor("#4f46e5");
                        });
                    });

                    if (account.DiscountPercent > 0)
                    {
                        column.Item().PaddingTop(8).Text($"Remise négociée de {account.DiscountPercent.ToString("0.##", French)} % déjà déduite de chaque dépôt.")
                            .FontSize(7.5f).Italic().FontColor(Colors.Grey.Darken1);
                    }

                    if (!string.IsNullOrWhiteSpace(invoice.Notes))
                    {
                        column.Item().PaddingTop(10).Background("#f8fafc").Padding(8).Text(invoice.Notes).FontSize(8.5f);
                    }

                    column.Item().PaddingTop(14).Text(
                        $"Paiement à réception{(account.PaymentTermsDays > 0 ? $" et au plus tard le {invoice.DueDate:dd/MM/yyyy}" : string.Empty)}, " +
                        $"en rappelant la référence {invoice.Number}.").FontSize(8);
                });
                page.Footer().Element(f => Footer(f, shop));
            });
        }).GeneratePdf();
    }

    private static void Header(IContainer container, CorporateInvoice invoice, ShopInfo shop)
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
                row.ConstantItem(200).Column(right =>
                {
                    right.Item().AlignRight().Text("FACTURE").FontSize(10).Bold().FontColor("#4f46e5");
                    right.Item().AlignRight().Text(invoice.Number).FontSize(16).Bold();
                    string status = invoice.Status switch
                    {
                        CorporateInvoiceStatus.Cancelled => "ANNULÉE",
                        CorporateInvoiceStatus.Paid => "PAYÉE",
                        _ => invoice.DueDate.Date < DateTime.Today ? "ÉCHUE" : "À RÉGLER"
                    };
                    string color = invoice.Status switch
                    {
                        CorporateInvoiceStatus.Cancelled => "#64748b",
                        CorporateInvoiceStatus.Paid => "#15803d",
                        _ => invoice.DueDate.Date < DateTime.Today ? "#b91c1c" : "#b45309"
                    };
                    right.Item().AlignRight().Text(status).FontSize(9).Bold().FontColor(color);
                });
            });
            column.Item().PaddingTop(8).LineHorizontal(1).LineColor("#c7d2fe");
        });
    }

    private static void Footer(IContainer container, ShopInfo shop)
    {
        container.Column(column =>
        {
            if (!string.IsNullOrWhiteSpace(shop.ReceiptFooter))
                column.Item().AlignCenter().Text(shop.ReceiptFooter).FontSize(7).FontColor(Colors.Grey.Medium);
            column.Item().PaddingTop(4).AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(6.5f).FontColor(Colors.Grey.Medium));
                text.Span($"{shop.Name} · document généré le {DateTime.Now:dd/MM/yyyy HH:mm} · page ");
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
            var right = r.ConstantItem(110).AlignRight().Text(Money(value, currency));
            if (bold)
            {
                left.Bold();
                right.Bold();
            }
        });
    }

    private static string Money(decimal value, string currency) => value.ToString("N0", French) + " " + currency;
}
