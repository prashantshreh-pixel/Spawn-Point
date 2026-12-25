using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data.Entities;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Data;

public static class RespawnDbSeeder
{
    public const string DefaultBranchId = "main";
    public const string DefaultLocationId = "floor-1";

    public static async Task SeedAsync(RespawnDbContext db, CancellationToken cancellationToken = default)
    {
        if (!await db.Pods.AnyAsync(cancellationToken))
        {
            var pods = new List<Pod>
            {
                CreateSeedPod(
                    Guid.Parse("11111111-1111-1111-1111-111111111101"),
                    "Pod 1 — PS5 Pro Lounge",
                    ConsoleType.PS5,
                    12.00m,
                    "pod-1-ps5"),
                CreateSeedPod(
                    Guid.Parse("11111111-1111-1111-1111-111111111102"),
                    "Pod 2 — PS5 DualSense Duo",
                    ConsoleType.PS5,
                    12.00m,
                    "pod-2-ps5"),
                CreateSeedPod(
                    Guid.Parse("11111111-1111-1111-1111-111111111103"),
                    "Pod 3 — Xbox Series X Arena",
                    ConsoleType.XboxSeriesX,
                    11.00m,
                    "pod-3-xbox"),
                CreateSeedPod(
                    Guid.Parse("11111111-1111-1111-1111-111111111104"),
                    "Pod 4 — Switch Party Couch",
                    ConsoleType.NintendoSwitch,
                    9.00m,
                    "pod-4-switch"),
                CreateSeedPod(
                    Guid.Parse("11111111-1111-1111-1111-111111111105"),
                    "Pod 5 — RTX 4090 Battle Station",
                    ConsoleType.GamingPC,
                    15.00m,
                    "pod-5-pc")
            };

            await db.Pods.AddRangeAsync(pods, cancellationToken);
        }

        if (!await db.MenuItems.AnyAsync(cancellationToken))
        {
            var menuItems = new List<MenuItem>
            {
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222201"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Monster Energy Ultra",
                    Category = "Drinks",
                    Price = 4.50m,
                    IsAvailable = true,
                    Description = "Ice-cold zero-sugar energy boost (500ml)."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222202"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Red Bull Classic",
                    Category = "Drinks",
                    Price = 4.75m,
                    IsAvailable = true,
                    Description = "Chilled energy drink served over ice."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222203"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Iced Caramel Latte",
                    Category = "Drinks",
                    Price = 5.25m,
                    IsAvailable = true,
                    Description = "Double-shot espresso, cold milk, and caramel drizzle."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222204"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Craft Root Beer",
                    Category = "Drinks",
                    Price = 3.50m,
                    IsAvailable = true,
                    Description = "Small-batch chilled root beer bottle."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222205"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Sparkling Yuzu Soda",
                    Category = "Drinks",
                    Price = 4.00m,
                    IsAvailable = true,
                    Description = "Crisp citrus sparkling refresher."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222206"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Loaded Nacho Platter",
                    Category = "Snacks",
                    Price = 8.50m,
                    IsAvailable = true,
                    Description = "Crispy tortilla chips, warm cheddar, jalapeños, and salsa."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222207"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Spicy Buffalo Wings (6pc)",
                    Category = "Snacks",
                    Price = 9.75m,
                    IsAvailable = true,
                    Description = "Glazed wings served with cool ranch dip."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222208"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Truffle Parmesan Fries",
                    Category = "Snacks",
                    Price = 6.50m,
                    IsAvailable = true,
                    Description = "Crispy shoestring fries tossed in truffle oil and herbs."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222209"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Cheesy Garlic Breadsticks",
                    Category = "Snacks",
                    Price = 5.75m,
                    IsAvailable = true,
                    Description = "Warm mozzarella breadsticks with house marinara."
                },
                new()
                {
                    Id = Guid.Parse("22222222-2222-2222-2222-222222222210"),
                    BranchId = DefaultBranchId,
                    LocationId = DefaultLocationId,
                    Name = "Controller-Clean Trail Mix",
                    Category = "Snacks",
                    Price = 4.25m,
                    IsAvailable = true,
                    Description = "Roasted almonds, pretzels, and dark chocolate bites."
                }
            };

            await db.MenuItems.AddRangeAsync(menuItems, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Pod CreateSeedPod(
        Guid id,
        string name,
        ConsoleType consoleType,
        decimal hourlyRate,
        string qrSlug) =>
        new()
        {
            Id = id,
            BranchId = DefaultBranchId,
            LocationId = DefaultLocationId,
            Name = name,
            ConsoleType = consoleType,
            HourlyRate = hourlyRate,
            QrSlug = qrSlug,
            MqttTopic = $"lounge/{DefaultBranchId}/pod/{id:D}/tv/power",
            Status = PodStatus.Available
        };
}
