using DeliveryTracker.Core.Data.Entities;
using MudBlazor;

namespace DeliveryTracker.Web.Components.Shared;

/// <summary>لون كل حالة بالواجهة.</summary>
public static class OrderStatusColors
{
    public static Color ColorOf(OrderStatus status) => status switch
    {
        OrderStatus.Assigned => Color.Warning,
        OrderStatus.Delivered => Color.Success,
        OrderStatus.Returned => Color.Error,
        _ => Color.Default,
    };
}
