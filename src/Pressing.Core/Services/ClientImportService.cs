using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

public record ImportClientsRequest(string Csv, bool DryRun);

public record ClientImportLineDto(int Line, string Name, string Status, string? Message);

/// <summary>Résultat d'un import : simulation (rien n'est écrit) ou import réel.</summary>
public record ClientImportResultDto(
    bool DryRun, int Total, int Created, int Duplicates, int Errors, IReadOnlyList<ClientImportLineDto> Lines);

/// <summary>
/// Import de clients depuis un fichier CSV exporté d'Excel ou d'un autre logiciel : séparateur « ; » ou « , »
/// détecté, colonnes reconnues par leur titre (français ou anglais), doublons (téléphone, e-mail) ignorés.
/// Les clients importés n'ont pas donné leur consentement : ils ne reçoivent aucun rappel tant qu'ils ne l'ont pas donné.
/// </summary>
public sealed class ClientImportService
{
    public const int MaxLines = 5000;
    public const int MaxLength = 2 * 1024 * 1024;

    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["first"] = ["prenom", "prénom", "first name", "firstname", "prenoms", "prénoms"],
        ["last"] = ["nom", "last name", "lastname", "nom de famille", "surname"],
        ["full"] = ["nom complet", "client", "name", "full name", "nom et prenom", "nom et prénom"],
        ["phone"] = ["telephone", "téléphone", "tel", "tél", "phone", "mobile", "portable", "numero", "numéro"],
        ["whatsapp"] = ["whatsapp"],
        ["email"] = ["email", "e-mail", "mail", "courriel"],
        ["address"] = ["adresse", "address", "quartier", "ville"],
        ["notes"] = ["notes", "note", "remarque", "remarques", "commentaire"]
    };

    private readonly PressingDbContext _db;
    private readonly ClientService _clients;
    private readonly AuditService _audit;

    public ClientImportService(PressingDbContext db, ClientService clients, AuditService audit)
    {
        _db = db;
        _clients = clients;
        _audit = audit;
    }

    public async Task<ClientImportResultDto> ImportAsync(ImportClientsRequest request, CurrentUser user, CancellationToken ct = default)
    {
        string csv = request.Csv ?? string.Empty;
        if (csv.Length == 0) throw new ArgumentException("Le fichier est vide.");
        if (csv.Length > MaxLength) throw new ArgumentException("Fichier trop volumineux (2 Mo au plus) : découpez-le en plusieurs fichiers.");

        List<string[]> rows = Parse(csv);
        if (rows.Count < 2) throw new ArgumentException("Le fichier doit contenir une ligne de titres puis au moins un client.");
        if (rows.Count - 1 > MaxLines) throw new ArgumentException($"{MaxLines} clients au plus par import : découpez le fichier.");

        Dictionary<string, int> columns = MapColumns(rows[0]);
        if (!columns.ContainsKey("phone") || !(columns.ContainsKey("first") || columns.ContainsKey("full")))
        {
            throw new ArgumentException(
                "Colonnes introuvables : il faut au moins « Prénom » (ou « Nom complet ») et « Téléphone ». " +
                "Colonnes facultatives : Nom, WhatsApp, E-mail, Adresse, Notes.");
        }

        HashSet<string> phones = (await _db.Clients.AsNoTracking().Select(c => c.PhoneNormalized).ToListAsync(ct)).ToHashSet();
        HashSet<string> emails = (await _db.Clients.AsNoTracking().Where(c => c.Email != null).Select(c => c.Email!.ToLower()).ToListAsync(ct))
            .ToHashSet();

        var lines = new List<ClientImportLineDto>();
        int created = 0, duplicates = 0, errors = 0;
        for (int i = 1; i < rows.Count; i++)
        {
            string[] row = rows[i];
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            int lineNumber = i + 1;
            string Cell(string key) => columns.TryGetValue(key, out int index) && index < row.Length ? row[index].Trim() : string.Empty;

            string first = Cell("first"), last = Cell("last");
            if (first.Length == 0 && Cell("full") is { Length: > 0 } full)
            {
                string[] parts = full.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                first = parts[0];
                last = parts.Length > 1 ? parts[1] : last;
            }

            string name = $"{first} {last}".Trim();
            string phone = Cell("phone");
            string email = Cell("email");
            string? problem = first.Length == 0 ? "prénom manquant"
                : phone.Length == 0 ? "téléphone manquant"
                : first.Length > 80 || last.Length > 80 ? "nom trop long"
                : email.Length > 0 && !email.Contains('@') ? "e-mail invalide"
                : null;
            if (problem is not null)
            {
                errors++;
                lines.Add(new ClientImportLineDto(lineNumber, name, "error", problem));
                continue;
            }

            string normalized = PhoneNormalizer.Normalize(phone);
            if (!phones.Add(normalized) || (email.Length > 0 && !emails.Add(email.ToLowerInvariant())))
            {
                duplicates++;
                lines.Add(new ClientImportLineDto(lineNumber, name, "duplicate", "déjà enregistré (même téléphone ou e-mail)"));
                continue;
            }

            if (request.DryRun)
            {
                created++;
                lines.Add(new ClientImportLineDto(lineNumber, name, "ok", null));
                continue;
            }

            try
            {
                string whatsapp = Cell("whatsapp");
                string? address = NullIfEmpty(Cell("address"));
                string? notes = NullIfEmpty(Cell("notes"));
                await _clients.CreateAsync(new CreateClientRequest(first, last, phone, whatsapp.Length > 0 ? whatsapp : phone,
                    NullIfEmpty(email), address, notes, null, false), user, ct);
                created++;
                lines.Add(new ClientImportLineDto(lineNumber, name, "ok", null));
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                errors++;
                lines.Add(new ClientImportLineDto(lineNumber, name, "error", ex.Message));
            }
        }

        if (!request.DryRun)
        {
            await _audit.LogAsync(user, "import", "Client", null,
                $"Import CSV : {created} client(s) créé(s), {duplicates} doublon(s), {errors} erreur(s)", ct: ct);
        }

        return new ClientImportResultDto(request.DryRun, created + duplicates + errors, created, duplicates, errors, lines);
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static Dictionary<string, int> MapColumns(string[] header)
    {
        var map = new Dictionary<string, int>();
        for (int i = 0; i < header.Length; i++)
        {
            string title = Simplify(header[i]);
            foreach ((string key, string[] names) in Aliases)
            {
                if (!map.ContainsKey(key) && names.Any(n => Simplify(n) == title))
                {
                    map[key] = i;
                    break;
                }
            }
        }

        return map;
    }

    private static string Simplify(string text)
    {
        string decomposed = text.Trim().Trim('﻿').ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .Replace('_', ' ').Replace('-', ' ').Trim();
    }

    /// <summary>CSV (RFC 4180) : guillemets, guillemets doublés, retours à la ligne dans une cellule ; séparateur détecté.</summary>
    internal static List<string[]> Parse(string csv)
    {
        string firstLine = csv.Split('\n', 2)[0];
        char separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
        if (firstLine.Count(c => c == '\t') > firstLine.Count(c => c == separator)) separator = '\t';

        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                row.Add(cell.ToString());
                cell.Clear();
                rows.Add(row.ToArray());
                row.Clear();
            }
            else cell.Append(c);
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row.ToArray());
        }

        return rows;
    }
}
