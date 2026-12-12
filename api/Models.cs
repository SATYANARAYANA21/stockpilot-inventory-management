using Microsoft.EntityFrameworkCore;

namespace StockPilot.Api;

public sealed class Item
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public int ReorderPoint { get; set; }
}

public sealed class Warehouse
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Code { get; set; }
    public required string Name { get; set; }
}

public sealed class Balance
{
    public Guid ItemId { get; set; }
    public Guid WarehouseId { get; set; }
    public int OnHand { get; set; }
    public Item Item { get; set; } = null!;
    public Warehouse Warehouse { get; set; } = null!;
}

public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Login { get; set; }
    public required string Role { get; set; }
    public string PasswordHash { get; set; } = "";
}

public sealed class Movement
{
    public long Id { get; set; }
    public Guid ItemId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid AccountId { get; set; }
    public int Change { get; set; }
    public int ResultingBalance { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Item Item { get; set; } = null!;
    public Warehouse Warehouse { get; set; } = null!;
    public Account Account { get; set; } = null!;
}

public class InventoryDb : DbContext
{
    public InventoryDb(DbContextOptions<InventoryDb> options) : base(options) { }

    protected InventoryDb(DbContextOptions options) : base(options) { }
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Balance> Balances => Set<Balance>();
    public DbSet<Movement> Movements => Set<Movement>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var items = model.Entity<Item>();
        items.Property(x => x.Sku).HasMaxLength(40);
        items.Property(x => x.Name).HasMaxLength(120);
        items.HasIndex(x => x.Sku).IsUnique();
        items.ToTable(t => t.HasCheckConstraint("CK_Items_ReorderPoint", "\"ReorderPoint\" >= 0"));

        var warehouses = model.Entity<Warehouse>();
        warehouses.Property(x => x.Code).HasMaxLength(40);
        warehouses.Property(x => x.Name).HasMaxLength(120);
        warehouses.HasIndex(x => x.Code).IsUnique();

        var accounts = model.Entity<Account>();
        accounts.Property(x => x.Login).HasMaxLength(64);
        accounts.Property(x => x.Role).HasMaxLength(12);
        accounts.HasIndex(x => x.Login).IsUnique();
        accounts.ToTable(t => t.HasCheckConstraint("CK_Accounts_Role", "\"Role\" IN ('Admin', 'Employee')"));

        var balances = model.Entity<Balance>();
        balances.HasKey(x => new { x.ItemId, x.WarehouseId });
        balances.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        balances.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        balances.ToTable(t => t.HasCheckConstraint("CK_Balances_OnHand", "\"OnHand\" >= 0"));

        var movements = model.Entity<Movement>();
        movements.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        movements.ToTable(t => t.HasCheckConstraint("CK_Movements_Change", "\"Change\" <> 0 AND \"ResultingBalance\" >= 0"));
    }
}

public sealed class PostgresInventoryDb(DbContextOptions<PostgresInventoryDb> options) : InventoryDb(options);
