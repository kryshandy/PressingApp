using Pressing.Core;
using Pressing.Desktop.Ui;
using Pressing.Desktop.Views;

namespace Pressing.Desktop.Services;

/// <summary>Une entrÃ©e de la barre latÃ©rale et la fabrique de son Ã©cran.</summary>
public sealed record NavItem(
    string Key,
    string Title,
    string Glyph,
    string Section,
    Func<IAppHost, BaseView> Create,
    Func<UserRole, bool> IsAllowed,
    string? Shortcut = null);

/// <summary>
/// <b>Registre de navigation</b> : pour ajouter un Ã©cran, crÃ©ez un <see cref="BaseView"/> puis ajoutez une ligne
/// Ã  <see cref="Items"/> (clÃ©, titre, icÃ´ne, section, fabrique, rÃ´les autorisÃ©s). La barre latÃ©rale, le contrÃ´le
/// d'accÃ¨s par rÃ´le et la navigation s'en servent automatiquement.
/// </summary>
public static class NavRegistry
{
    public const string Dashboard = "dashboard";
    public const string NewOrder = "new-order";
    public const string Orders = "orders";
    public const string Clients = "clients";
    public const string Pickups = "pickups";
    public const string UnclaimedItems = "unclaimed-items";
    public const string Cash = "cash";
    public const string Unpaid = "unpaid";
    public const string Tariffs = "tariffs";
    public const string Promotions = "promotions";
    public const string Reports = "reports";
    public const string Staff = "staff";
    public const string Settings = "settings";
    public const string Account = "account";
    public const string Reminders = "reminders";
    public const string Complaints = "complaints";
    public const string Workshop = "workshop";
    public const string Expenses = "expenses";

    public static readonly Func<UserRole, bool> Everyone = _ => true;
    public static readonly Func<UserRole, bool> ManagerOrAdmin = r => r is UserRole.Admin or UserRole.Manager;
    public static readonly Func<UserRole, bool> AdminOnly = r => r == UserRole.Admin;

    /// <summary>
    /// Toutes les entrÃ©es, dans l'ordre d'affichage. 
    /// </summary>
    public static readonly IReadOnlyList<NavItem> Items = new List<NavItem>
    {
        new(Dashboard, "Tableau de bord", Icons.Dashboard, "Quotidien", h => new DashboardView(h), Everyone),
        new(NewOrder, "Nouveau dÃ©pÃ´t", Icons.Add, "Quotidien", h => new NewOrderView(h), Everyone, "F2"),
        new(Orders, "Commandes", Icons.Orders, "Quotidien", h => new OrdersView(h), Everyone),
        new(Clients, "Clients", Icons.Clients, "Quotidien", h => new ClientsView(h), Everyone),
        new(Pickups, "Retraits", Icons.Pickup, "Quotidien", h => new PickupView(h), Everyone),
        new(UnclaimedItems, "Vêtements non récupérés", Icons.Workshop, "Atelier", h => new UnclaimedItemsView(h), Everyone),
        new(Cash, "Caisse", Icons.Cash, "Finances", h => new CashView(h), Everyone),
        new(Unpaid, "ImpayÃ©s", Icons.Unpaid, "Finances", h => new OutstandingView(h), Everyone),
        new(Expenses, "DÃ©penses", Icons.Money, "Finances", h => new ExpensesView(h), Everyone),
        new(Tariffs, "Tarifs", Icons.Tariffs, "Finances", h => new TariffsView(h), Everyone),
        new(Promotions, "Promotions", Icons.Promotions, "Administration",
            h => new PromotionsView(h), ManagerOrAdmin),
        new(Reports, "Rapports", Icons.Reports, "Administration",
            h => new ReportsView(h), ManagerOrAdmin),
        new(Staff, "Personnel", Icons.Staff, "Administration",
            h => new StaffView(h), AdminOnly),
        new(Settings, "ParamÃ¨tres", Icons.Settings, "Administration",
            h => new SettingsView(h), ManagerOrAdmin),
        new(Account, "Mon compte", Icons.Account, "Compte", h => new AccountView(h), Everyone),
        new(Workshop, "Atelier", Icons.Workshop, "Atelier", h => new WorkshopView(h), Everyone),
        new(Complaints, "Réclamations", Icons.Workshop, "Relation client", h => new ComplaintsView(h), Everyone),
        new(Reminders, "Rappels", Icons.Bell, "Relation client", h => new RemindersView(h), ManagerOrAdmin)
    };

    public static NavItem? Find(string key) => Items.FirstOrDefault(i => i.Key == key);

    /// <summary>ClÃ©s dont l'Ã©cran doit rester actif dans le menu quand une vue de dÃ©tail est ouverte.</summary>
    public static string MenuKeyFor(string key) => key;
}


