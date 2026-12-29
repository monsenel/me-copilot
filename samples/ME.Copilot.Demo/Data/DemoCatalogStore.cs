namespace ME.Copilot.Demo.Data;

public sealed record DemoProduct(
    string Sku,
    string Name,
    string Category,
    decimal Price,
    int Stock,
    double Rating)
{
    public string StockStatus => Stock switch
    {
        <= 0 => "Out of Stock",
        <= 10 => "Low Stock",
        _ => "In Stock",
    };
}

public sealed record DemoOrder(
    string OrderId,
    string CustomerName,
    string CustomerEmail,
    int ItemCount,
    decimal Total,
    string Status,
    DateOnly OrderDate);

public sealed record DemoCustomer(
    string CustomerId,
    string Name,
    string Email,
    string Segment,
    string City,
    int OrderCount,
    decimal TotalSpent,
    bool IsActive);

/// <summary>
/// Seeded in-memory commerce dataset shared by the demo pages and Copilot tools.
/// </summary>
public sealed class DemoCatalogStore
{
    public IReadOnlyList<DemoProduct> Products { get; } =
    [
        new("PRD-101", "Pro Wireless Mechanical Keyboard", "Workspace", 149.00m, 42, 4.8),
        new("PRD-102", "UltraWide 34\" QHD Monitor", "Electronics", 599.00m, 8, 4.9),
        new("PRD-103", "Noise-Cancelling Studio Headphones", "Audio", 279.00m, 25, 4.7),
        new("PRD-104", "USB-C 100W GaN Dock & Hub", "Accessories", 89.00m, 5, 4.6),
        new("PRD-105", "Ergonomic Vertical Mouse", "Workspace", 69.00m, 64, 4.5),
        new("PRD-106", "NVMe 2TB Portable SSD", "Storage", 189.00m, 0, 4.9),
        new("PRD-107", "4K HDR Streaming Webcam", "Electronics", 139.00m, 19, 4.4),
        new("PRD-108", "Studio Condenser USB Microphone", "Audio", 119.00m, 7, 4.7),
        new("PRD-109", "Aluminum Laptop Stand", "Accessories", 49.00m, 91, 4.6),
        new("PRD-110", "Thunderbolt 4 RAID Enclosure", "Storage", 349.00m, 3, 4.8),
    ];

    public IReadOnlyList<DemoOrder> Orders { get; } =
    [
        new("ORD-1052", "Nadia Karimi", "nadia@northstar.io", 3, 827.00m, "Processing", new DateOnly(2026, 3, 28)),
        new("ORD-1051", "Daniel Park", "dpark@acmelabs.dev", 2, 428.00m, "Shipped", new DateOnly(2026, 3, 27)),
        new("ORD-1050", "Sara Alavi", "sara@persiatech.ir", 4, 1146.00m, "Delivered", new DateOnly(2026, 3, 26)),
        new("ORD-1049", "Liam O'Connor", "liam@cloudforge.co", 1, 599.00m, "Pending", new DateOnly(2026, 3, 25)),
        new("ORD-1048", "Elena Rostova", "elena@vectra.ai", 5, 765.00m, "Delivered", new DateOnly(2026, 3, 24)),
        new("ORD-1047", "Reza Mohammadi", "reza@kavirsoft.com", 2, 338.00m, "Processing", new DateOnly(2026, 3, 23)),
        new("ORD-1046", "Hannah Chen", "hannah@lumina.design", 1, 279.00m, "Shipped", new DateOnly(2026, 3, 22)),
        new("ORD-1045", "Omar Farooq", "omar@crescentops.net", 3, 497.00m, "Cancelled", new DateOnly(2026, 3, 21)),
        new("ORD-1044", "Nadia Karimi", "nadia@northstar.io", 2, 688.00m, "Delivered", new DateOnly(2026, 3, 19)),
        new("ORD-1043", "Sara Alavi", "sara@persiatech.ir", 1, 349.00m, "Delivered", new DateOnly(2026, 3, 17)),
    ];

    public IReadOnlyList<DemoCustomer> Customers { get; } =
    [
        new("CUS-201", "Sara Alavi", "sara@persiatech.ir", "Enterprise", "Tehran", 14, 6840.00m, true),
        new("CUS-202", "Nadia Karimi", "nadia@northstar.io", "Enterprise", "Toronto", 11, 5420.00m, true),
        new("CUS-203", "Elena Rostova", "elena@vectra.ai", "Pro", "Berlin", 9, 3910.00m, true),
        new("CUS-204", "Daniel Park", "dpark@acmelabs.dev", "Pro", "Seoul", 7, 2875.00m, true),
        new("CUS-205", "Reza Mohammadi", "reza@kavirsoft.com", "Growth", "Isfahan", 6, 1960.00m, true),
        new("CUS-206", "Liam O'Connor", "liam@cloudforge.co", "Growth", "Dublin", 4, 1480.00m, true),
        new("CUS-207", "Hannah Chen", "hannah@lumina.design", "Starter", "Vancouver", 3, 845.00m, true),
        new("CUS-208", "Omar Farooq", "omar@crescentops.net", "Starter", "Dubai", 2, 610.00m, false),
    ];

    public decimal TotalRevenue => Orders
        .Where(o => !string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
        .Sum(o => o.Total);

    public int ActiveOrdersCount => Orders
        .Count(o => o.Status is "Pending" or "Processing" or "Shipped");

    public int LowOrOutOfStockCount => Products.Count(p => p.Stock <= 10);

    public int ActiveCustomersCount => Customers.Count(c => c.IsActive);

    public IReadOnlyDictionary<string, decimal> RevenueByCategory()
    {
        return Products
            .GroupBy(p => p.Category)
            .ToDictionary(
                g => g.Key,
                g => g.Sum(p => p.Price * Math.Max(1, 20 - Math.Min(p.Stock, 18))));
    }
}
