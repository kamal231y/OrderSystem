using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrderSystem.Api.Domain;

namespace OrderSystem.Api.Data;

/// <summary>
/// EF Core database context for the OrderSystem SQLite database.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Email).IsRequired().HasMaxLength(256);
            // Enforce unique email addresses at the database level.
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.PasswordHash).IsRequired();
            // Store enum as readable string ("Admin" / "Customer") in SQLite.
            entity.Property(u => u.Role).HasConversion<string>().IsRequired();
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Name).IsRequired().HasMaxLength(200);
            entity.Property(p => p.Price).HasPrecision(18, 2);
            entity.Property(p => p.StockQuantity).IsRequired();
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(o => o.Id);
            entity.Property(o => o.CreatedDate).IsRequired();
            entity.Property(o => o.Status).HasConversion<string>().IsRequired();
            entity.Property(o => o.TotalAmount).HasPrecision(18, 2);

            // Prevent deleting a user who already has orders.
            entity.HasOne(o => o.User)
                .WithMany(u => u.Orders)
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.HasKey(oi => oi.Id);
            entity.Property(oi => oi.Quantity).IsRequired();
            entity.Property(oi => oi.UnitPrice).HasPrecision(18, 2);

            // Deleting an order cascades to its order items.
            entity.HasOne(oi => oi.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(oi => oi.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            // Prevent deleting a product referenced by existing order items.
            entity.HasOne(oi => oi.Product)
                .WithMany()
                .HasForeignKey(oi => oi.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>
/// Seeds default Admin and Customer users on first startup.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, IPasswordHasher<User> passwordHasher, CancellationToken ct = default)
    {
        // Idempotent check: skip seeding if users already exist.
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        var admin = new User
        {
            Email = "admin@example.com",
            Role = UserRole.Admin
        };
        admin.PasswordHash = passwordHasher.HashPassword(admin, "Admin@123");

        var customer = new User
        {
            Email = "customer@example.com",
            Role = UserRole.Customer
        };
        customer.PasswordHash = passwordHasher.HashPassword(customer, "Customer@123");

        db.Users.AddRange(admin, customer);
        await db.SaveChangesAsync(ct);
    }
}
