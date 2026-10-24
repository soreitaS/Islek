using Islek.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Islek.Api.Modules.Identity;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(UserManager<IslekIdentityUser> users, SignInManager<IslekIdentityUser> signIn,
    IslekIdentityDbContext identity) : ControllerBase
{
    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult Csrf([FromServices] IAntiforgery antiforgery) =>
        Ok(new { requestToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<UserResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName))
            return Problem(statusCode: 400, title: "Görünen ad boş olamaz.");
        var user = new IslekIdentityUser
        {
            Id = Guid.NewGuid(), UserName = request.Email.Trim(), Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim()
        };
        await using var transaction = await identity.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await users.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(x => x.Code is "DuplicateUserName" or "DuplicateEmail"))
                    return Problem(statusCode: 409, title: "Bu e-posta ile kayıt oluşturulamıyor.");
                return Problem(statusCode: 400, title: "Parola en az 12 karakter, büyük/küçük harf ve rakam içermelidir.");
            }
            // Aynı transaction: Identity ve ortak profil ya birlikte oluşur ya hiç oluşmaz.
            // Oturum değeri transaction sonuna kadar, yalnızca sunucunun ürettiği kullanıcı kimliğidir.
            await identity.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('islek.user_id', {user.Id.ToString()}, true)", cancellationToken);
            await identity.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO islek.users (id, display_name) VALUES ({user.Id}, {user.DisplayName})
                """, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return StatusCode(201, new UserResponse(user.Id, user.Email!, user.DisplayName));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Problem(statusCode: 409, title: "Bu e-posta ile kayıt oluşturulamıyor.");
        }
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !(await signIn.PasswordSignInAsync(user, request.Password, false, lockoutOnFailure: true)).Succeeded)
            return Problem(statusCode: 401, title: "Giriş bilgileri geçersiz veya hesap geçici olarak kilitli.");
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserResponse>> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? Unauthorized() : Ok(new UserResponse(user.Id, user.Email!, user.DisplayName));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var user = await users.GetUserAsync(User);
        if (user is not null)
        {
            var result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
                return Problem(statusCode: 409, title: "Oturumlar kapatılamadı; tekrar deneyin.");
        }
        await signIn.SignOutAsync();
        return NoContent();
    }
}
