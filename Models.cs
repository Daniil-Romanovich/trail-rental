using Microsoft.EntityFrameworkCore;

public class Gear
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public int Rate { get; set; }
}

public class Rental
{
    public int Id { get; set; }
    public int GearId { get; set; }
    public Gear Gear { get; set; } = null!;
    public required string Customer { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public int Total { get; set; }
    public string Status { get; set; } = "reserved";
    public DateTime? PaidAt { get; set; }
}

public class Store(DbContextOptions<Store> options) : DbContext(options)
{
    public DbSet<Gear> Equipment => Set<Gear>();
    public DbSet<Rental> Rentals => Set<Rental>();
}

public record Login(string Username, string Password);
public record Booking(int GearId, DateOnly Start, DateOnly End);
public record NewGear(string Name, string Category, int Rate);
