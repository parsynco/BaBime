using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace InsuHub.Infrastructure.Identity;

public sealed class CustomerJwtIssuer(IOptions<CustomerJwtOptions> options)
{
    private readonly CustomerJwtOptions _options = options.Value;

    /// <summary>
    /// claim tenant. `tid` JwtSecurityTokenHandler
    /// outbound map URI.
    /// </summary>
    public const string TenantCodeClaim = "tenant_code";

    public CustomerAuthResult Issue(CustomerUser user)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(Math.Max(5, _options.AccessTokenMinutes));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(TenantCodeClaim, user.TenantCode),
            new Claim(ClaimTypes.Role, "customer"),
            new Claim("phone", user.PhoneNumber),
        };

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: creds);

        return new CustomerAuthResult(
            user.Id,
            user.TenantCode,
            user.PhoneNumber,
            new JwtSecurityTokenHandler().WriteToken(token),
            expires);
    }

    public static string GenerateRefreshToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }

    public static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(bytes);
    }

    public TokenValidationParameters BuildValidationParameters()
    {
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,
            ValidateAudience = true,
            ValidAudience = _options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role,
        };
    }
}
