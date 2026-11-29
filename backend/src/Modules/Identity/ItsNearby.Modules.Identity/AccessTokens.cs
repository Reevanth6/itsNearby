using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// Signs and describes 15-minute JWT access tokens (ADR-08, DEC-003). Stateless: logout revokes the refresh
/// token, and an access token lives out its lifetime (01 §1.3 "within access token lifetime").
/// </summary>
public sealed class AccessTokens(SessionOptions options)
{
    private readonly JsonWebTokenHandler _handler = new();

    public SymmetricSecurityKey SigningKey { get; } = new(Encoding.UTF8.GetBytes(options.SigningKey));

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidIssuer = options.Issuer,
        ValidAudience = options.Audience,
        IssuerSigningKey = SigningKey,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(options.ClockSkewSeconds)
    };

    public string Create(Guid userId, Guid sessionId, DateTimeOffset issuedAt, DateTimeOffset expiresAt) =>
        _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity([
                new Claim(IdentityClaims.UserId, userId.ToString()),
                new Claim(IdentityClaims.SessionId, sessionId.ToString())
            ]),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
}
