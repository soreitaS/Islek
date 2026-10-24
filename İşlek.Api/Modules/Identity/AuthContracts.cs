using System.ComponentModel.DataAnnotations;

namespace Islek.Api.Modules.Identity;

public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    [Required, StringLength(200, MinimumLength = 1)] string DisplayName);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(128)] string Password);

public sealed record UserResponse(Guid UserId, string Email, string DisplayName);
