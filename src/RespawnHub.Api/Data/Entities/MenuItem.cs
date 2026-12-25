namespace RespawnHub.Api.Data.Entities;

public class MenuItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public bool IsAvailable { get; set; } = true;
    public string Description { get; set; } = string.Empty;
}
