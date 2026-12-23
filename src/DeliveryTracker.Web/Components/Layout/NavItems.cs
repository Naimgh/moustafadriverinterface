using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace DeliveryTracker.Web.Components.Layout;

/// <summary>
/// قائمة الصفحات بمكان واحد: القائمة الجانبية وشريط الموبايل بيقروا منها.
/// AdminOnly: ما بتطلع للموظف.
/// </summary>
public record NavItem(
    string Title,
    string ShortTitle,
    string Href,
    string Icon,
    bool InBottomBar,
    NavLinkMatch Match = NavLinkMatch.Prefix,
    bool AdminOnly = false);

public static class NavItems
{
    public static readonly IReadOnlyList<NavItem> All =
    [
        new("الرئيسية", "الرئيسية", "/", Icons.Material.Filled.Dashboard, true, NavLinkMatch.All),
        new("الطلبيات", "الطلبيات", "orders", Icons.Material.Filled.Inventory2, true),
        new("بحث سريع", "بحث", "search", Icons.Material.Filled.Search, true),
        new("استيراد من PDF", "استيراد", "import", Icons.Material.Filled.UploadFile, false),
        new("الدرايفرية", "الدرايفرية", "drivers", Icons.Material.Filled.TwoWheeler, true, AdminOnly: true),
        new("التسكير اليومي", "التسكير", "settlements", Icons.Material.Filled.PointOfSale, true),
        new("المستخدمين", "المستخدمين", "users", Icons.Material.Filled.ManageAccounts, false, AdminOnly: true),
        new("الإعدادات", "الإعدادات", "settings", Icons.Material.Filled.Settings, false, AdminOnly: true),
    ];

    public static IEnumerable<NavItem> For(bool isAdmin) => All.Where(i => isAdmin || !i.AdminOnly);
}
