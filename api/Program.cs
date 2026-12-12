using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StockPilot.Api;
using Npgsql;

var command = args.FirstOrDefault() is "migrate" or "create-admin" ? args[0] : null;
var builder = WebApplication.CreateBuilder(command is null ? args : args[1..]);
var connection = builder.Configuration.GetConnectionString("Inventory");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Set ConnectionStrings__Inventory.");

switch (builder.Configuration["Database:Provider"] ?? "SqlServer")
{
    case "SqlServer":
        builder.Services.AddDbContext<InventoryDb>(options => options.UseSqlServer(connection));
        break;
    case "PostgreSQL":
        if (builder.Environment.IsProduction() &&
            new NpgsqlConnectionStringBuilder(connection).SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("PostgreSQL in Production requires SSL Mode=VerifyFull.");
        builder.Services.AddDbContext<InventoryDb, PostgresInventoryDb>(options => options.UseNpgsql(connection));
        break;
    default:
        throw new InvalidOperationException("Set Database__Provider to SqlServer or PostgreSQL.");
}
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddProblemDetails();

if (command is not null)
{
    await using var bootstrap = builder.Build();
    await using var scope = bootstrap.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<InventoryDb>();
    if (command == "migrate")
    {
        await db.Database.MigrateAsync();
        Console.WriteLine("Inventory migrations applied.");
        return;
    }

    var login = builder.Configuration["Bootstrap:Login"];
    var password = builder.Configuration["Bootstrap:Password"];
    if (!Sessions.ValidCredentials(login, password))
        throw new InvalidOperationException("Set Bootstrap__Login and Bootstrap__Password. See the README for length limits.");

    await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    if (await db.Accounts.AnyAsync(account => account.Role == "Admin"))
    {
        Console.WriteLine("An administrator already exists.");
        return;
    }
    var admin = Sessions.NewAccount(login!, password!, "Admin",
        scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>());
    db.Accounts.Add(admin);
    await db.SaveChangesAsync();
    await tx.CommitAsync();
    Console.WriteLine("Administrator created.");
    return;
}

var secret = builder.Configuration["Auth:SigningKey"];
if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
    throw new InvalidOperationException("Set Auth__SigningKey to a random secret of at least 32 bytes.");
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
builder.Services.AddSingleton(new Sessions(key));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = Sessions.Issuer,
        ValidAudience = Sessions.Audience,
        IssuerSigningKey = key,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(15),
        NameClaimType = "sub",
        RoleClaimType = ClaimTypes.Role
    };
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            context.Token = context.Request.Cookies[Sessions.CookieName];
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorizationBuilder().AddPolicy("Admin", policy => policy.RequireRole("Admin"));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("sign-in", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1)
        }));
});

var frontendOrigin = builder.Configuration["Hosting:FrontendOrigin"];
if (!string.IsNullOrWhiteSpace(frontendOrigin))
{
    if (!Uri.TryCreate(frontendOrigin, UriKind.Absolute, out var origin) ||
        origin.Scheme != Uri.UriSchemeHttps || origin.GetLeftPart(UriPartial.Authority) != frontendOrigin ||
        !string.IsNullOrEmpty(origin.UserInfo))
        throw new InvalidOperationException("Set Hosting__FrontendOrigin to an HTTPS origin without a trailing slash.");

    builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
        policy.WithOrigins(frontendOrigin).WithMethods("GET", "POST", "PUT", "DELETE")
            .WithHeaders("Content-Type").AllowCredentials()));
}

var app = builder.Build();
app.UseExceptionHandler();
if (!string.IsNullOrWhiteSpace(frontendOrigin)) app.UseCors();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        var fetchSite = context.Request.Headers["Sec-Fetch-Site"].ToString();
        var method = context.Request.Method;
        var requestOrigin = context.Request.Headers.Origin.ToString();
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) &&
            (fetchSite is "cross-site" or "same-site" ||
             (!string.IsNullOrWhiteSpace(frontendOrigin) && requestOrigin.Length != 0 && requestOrigin != frontendOrigin)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapGet("/ready", () => Results.Ok(new { status = "ready" }));
app.MapGet("/health", async (InventoryDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapStockPilot();
app.MapFallback(async context =>
{
    if (context.Request.Path.StartsWithSegments("/api") ||
        !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
    {
        context.Response.StatusCode = 404;
        return;
    }

    var index = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
    if (!index.Exists)
    {
        context.Response.StatusCode = 404;
        return;
    }
    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.SendFileAsync(index);
});
app.Run();
