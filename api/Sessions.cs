using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace StockPilot.Api;

public sealed partial class Sessions(SymmetricSecurityKey key)
{
    public const string Issuer = "StockPilot";
    public const string Audience = "StockPilot.Web";
    public const string CookieName = "stockpilot_session";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(4);

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{3,64}\z")]
    private static partial Regex LoginPattern();

    public static bool ValidCredentials(string? login, string? password) =>
        login is not null && LoginPattern().IsMatch(login) && password is { Length: >= 12 and <= 128 };

    public static Account NewAccount(string login, string password, string role, IPasswordHasher<Account> hasher)
    {
        var account = new Account { Login = login.ToLowerInvariant(), Role = role };
        account.PasswordHash = hasher.HashPassword(account, password);
        return account;
    }

    public static CookieOptions CookieOptions(IHostEnvironment environment) => new()
    {
        HttpOnly = true,
        Secure = !environment.IsDevelopment(),
        SameSite = SameSiteMode.Strict,
        Path = "/api"
    };

    public void SignIn(HttpContext context, Account account, IHostEnvironment environment)
    {
        var expires = DateTime.UtcNow.Add(Lifetime);
        var jwt = new JwtSecurityToken(Issuer, Audience,
            [
                new(JwtRegisteredClaimNames.Sub, account.Id.ToString()),
                new("login", account.Login),
                new(ClaimTypes.Role, account.Role)
            ],
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var cookie = CookieOptions(environment);
        cookie.Expires = new DateTimeOffset(expires);
        context.Response.Cookies.Append(CookieName, new JwtSecurityTokenHandler().WriteToken(jwt), cookie);
    }
}
