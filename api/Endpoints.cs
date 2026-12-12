using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace StockPilot.Api;

public static class Endpoints
{
    private sealed record Credentials(string? Login, string? Password);
    private sealed record AccountInput(string? Login, string? Password, string? Role);
    private sealed record ItemInput(string? Sku, string? Name, int? ReorderPoint);
    private sealed record WarehouseInput(string? Code, string? Name);
    private sealed record StockInput(Guid ItemId, Guid WarehouseId, int Change);

    public static void MapStockPilot(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        api.MapPost("/session", SignIn).RequireRateLimiting("sign-in");
        var secured = api.MapGroup("").RequireAuthorization();
        secured.MapGet("/session", (ClaimsPrincipal user) => Results.Ok(new
        {
            login = user.FindFirstValue("login"), role = user.FindFirstValue(ClaimTypes.Role)
        }));
        secured.MapDelete("/session", (HttpContext context, IHostEnvironment environment) =>
        {
            context.Response.Cookies.Delete(Sessions.CookieName, Sessions.CookieOptions(environment));
            return Results.NoContent();
        });

        secured.MapGet("/items", async (InventoryDb db, CancellationToken ct) =>
            await db.Items.AsNoTracking().OrderBy(x => x.Sku).ToListAsync(ct));
        secured.MapGet("/warehouses", async (InventoryDb db, CancellationToken ct) =>
            await db.Warehouses.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct));
        secured.MapGet("/balances", ListBalances);
        secured.MapGet("/movements", ListMovements);
        secured.MapPost("/movements", MoveStock);

        var admin = secured.MapGroup("").RequireAuthorization("Admin");
        admin.MapPost("/items", (ItemInput input, InventoryDb db, CancellationToken ct) => SaveItem(null, input, db, ct));
        admin.MapPut("/items/{id:guid}", (Guid id, ItemInput input, InventoryDb db, CancellationToken ct) => SaveItem(id, input, db, ct));
        admin.MapDelete("/items/{id:guid}", DeleteItem);
        admin.MapPost("/warehouses", (WarehouseInput input, InventoryDb db, CancellationToken ct) => SaveWarehouse(null, input, db, ct));
        admin.MapPut("/warehouses/{id:guid}", (Guid id, WarehouseInput input, InventoryDb db, CancellationToken ct) => SaveWarehouse(id, input, db, ct));
        admin.MapDelete("/warehouses/{id:guid}", DeleteWarehouse);
        admin.MapPost("/accounts", CreateAccount);
    }

    private static async Task<IResult> SignIn(Credentials input, InventoryDb db,
        IPasswordHasher<Account> hasher, Sessions sessions, HttpContext context,
        IHostEnvironment environment, CancellationToken ct)
    {
        if (!Sessions.ValidCredentials(input.Login, input.Password))
            return Failure(401, "Invalid username or password.");

        var login = input.Login!.ToLowerInvariant();
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Login == login, ct);
        if (account is null || hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password!)
            == PasswordVerificationResult.Failed)
            return Failure(401, "Invalid username or password.");

        sessions.SignIn(context, account, environment);
        return Results.Ok(new { account.Login, account.Role });
    }

    private static async Task<IResult> CreateAccount(AccountInput input, InventoryDb db,
        IPasswordHasher<Account> hasher, CancellationToken ct)
    {
        if (!Sessions.ValidCredentials(input.Login, input.Password) || input.Role is not ("Admin" or "Employee"))
            return Failure(400, "Use a valid username, a password with 12–128 characters, and a supported role.");

        var account = Sessions.NewAccount(input.Login!, input.Password!, input.Role, hasher);
        db.Accounts.Add(account);
        var conflict = await SaveCatalog(db, "That username already exists.", ct);
        return conflict ?? Results.Json(new { account.Id, account.Login, account.Role }, statusCode: 201);
    }

    private static async Task<IResult> SaveItem(Guid? id, ItemInput input, InventoryDb db, CancellationToken ct)
    {
        var sku = input.Sku?.Trim().ToUpperInvariant();
        var name = input.Name?.Trim();
        if (!ValidText(sku, name) || input.ReorderPoint is not >= 0)
            return Failure(400, "Enter a SKU, a name, and a non-negative reorder point.");

        var item = id is { } itemId ? await db.Items.FindAsync([itemId], ct) : new Item { Sku = "", Name = "" };
        if (item is null) return Results.NotFound();

        item.Sku = sku!;
        item.Name = name!;
        item.ReorderPoint = input.ReorderPoint.Value;
        if (id is null) db.Items.Add(item);
        var conflict = await SaveCatalog(db, "That SKU already exists or the product changed.", ct);
        return conflict ?? Results.Json(item, statusCode: id is null ? 201 : 200);
    }

    private static async Task<IResult> SaveWarehouse(Guid? id, WarehouseInput input, InventoryDb db, CancellationToken ct)
    {
        var code = input.Code?.Trim().ToUpperInvariant();
        var name = input.Name?.Trim();
        if (!ValidText(code, name)) return Failure(400, "Enter a warehouse code and name.");

        var warehouse = id is { } warehouseId ? await db.Warehouses.FindAsync([warehouseId], ct) : new Warehouse { Code = "", Name = "" };
        if (warehouse is null) return Results.NotFound();

        warehouse.Code = code!;
        warehouse.Name = name!;
        if (id is null) db.Warehouses.Add(warehouse);
        var conflict = await SaveCatalog(db, "That warehouse code already exists or the warehouse changed.", ct);
        return conflict ?? Results.Json(warehouse, statusCode: id is null ? 201 : 200);
    }

    private static bool ValidText(string? code, string? name) =>
        code is { Length: >= 1 and <= 40 } && name is { Length: >= 1 and <= 120 };

    private static async Task<IResult> DeleteItem(Guid id, InventoryDb db, CancellationToken ct)
    {
        var item = await db.Items.FindAsync([id], ct);
        if (item is null) return Results.NotFound();
        db.Items.Remove(item);
        return await SaveCatalog(db, "Products with stock or movement history cannot be deleted.", ct)
            ?? Results.NoContent();
    }

    private static async Task<IResult> DeleteWarehouse(Guid id, InventoryDb db, CancellationToken ct)
    {
        var warehouse = await db.Warehouses.FindAsync([id], ct);
        if (warehouse is null) return Results.NotFound();
        db.Warehouses.Remove(warehouse);
        return await SaveCatalog(db, "Warehouses with stock or movement history cannot be deleted.", ct)
            ?? Results.NoContent();
    }

    private static async Task<IResult?> SaveCatalog(InventoryDb db, string message, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException ||
            error.InnerException is SqlException { Number: 2601 or 2627 or 547 } or
                PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
        {
            return Failure(409, message);
        }
    }

    private static async Task<IResult> ListBalances(bool? low, InventoryDb db, CancellationToken ct)
    {
        var result = await db.Balances.AsNoTracking()
            .Where(x => low != true || x.OnHand <= x.Item.ReorderPoint)
            .OrderBy(x => x.Item.Sku).ThenBy(x => x.Warehouse.Code)
            .Select(x => new
            {
                x.ItemId, x.WarehouseId, x.Item.Sku, Product = x.Item.Name, Location = x.Warehouse.Name,
                x.OnHand, x.Item.ReorderPoint, Low = x.OnHand <= x.Item.ReorderPoint
            }).ToListAsync(ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ListMovements(InventoryDb db, CancellationToken ct)
    {
        var result = await db.Movements.AsNoTracking().OrderByDescending(x => x.Id).Take(100)
            .Select(x => new
            {
                x.Id, x.ItemId, x.WarehouseId, x.Item.Sku, Product = x.Item.Name,
                Location = x.Warehouse.Name, x.Change, x.ResultingBalance, x.RecordedAt, x.Account.Login
            }).ToListAsync(ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> MoveStock(StockInput input, ClaimsPrincipal user, InventoryDb db, CancellationToken ct)
    {
        if (input.ItemId == Guid.Empty || input.WarehouseId == Guid.Empty || input.Change is 0 or int.MinValue)
            return Failure(400, "Choose a product and warehouse and enter a nonzero quantity.");
        if (!Guid.TryParse(user.FindFirstValue("sub"), out var accountId)) return Results.Unauthorized();

        try
        {
            // Serializable reads protect both an existing row and a first movement for an empty bin.
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (!await db.Items.AnyAsync(x => x.Id == input.ItemId, ct) ||
                !await db.Warehouses.AnyAsync(x => x.Id == input.WarehouseId, ct))
                return Failure(404, "Product or warehouse does not exist.");

            var balance = await db.Balances.FindAsync([input.ItemId, input.WarehouseId], ct);
            var next = (long)(balance?.OnHand ?? 0) + input.Change;
            if (next < 0) return Failure(409, "There is not enough stock at that warehouse.");
            if (next > int.MaxValue) return Failure(400, "The resulting balance is too large.");

            if (balance is null)
            {
                balance = new Balance { ItemId = input.ItemId, WarehouseId = input.WarehouseId };
                db.Balances.Add(balance);
            }
            balance.OnHand = (int)next;
            db.Movements.Add(new Movement
            {
                ItemId = input.ItemId, WarehouseId = input.WarehouseId, AccountId = accountId,
                Change = input.Change, ResultingBalance = balance.OnHand, RecordedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Json(new { balance.OnHand }, statusCode: 201);
        }
        catch (Exception error) when (IsStockConflict(error is DbUpdateException update ? update.InnerException : error))
        {
            return Failure(409, "Another stock change ran at the same time. Try again.");
        }
    }

    private static bool IsStockConflict(Exception? error) => error is
        SqlException { Number: 1205 or 2601 or 2627 } or
        PostgresException
        {
            SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                or PostgresErrorCodes.UniqueViolation
        };

    private static IResult Failure(int status, string message) => Results.Problem(statusCode: status, detail: message);
}
