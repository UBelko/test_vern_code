using DataAccessLayer.Entities;
using DataAccessLayer.UnitOfWork;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebApi.Auth;

namespace WebApi.Features.Auth.Commands;

public sealed class LoginCommand(IUnitOfWork unitOfWork, IPasswordHasher<User> hasher, AccessTokenService tokens)
{
    public async Task<LoginResponse?> ExecuteAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await unitOfWork.GetRepository<User>().Query()
            .FirstOrDefaultAsync(x => x.Email == request.Email, ct);
        if (user == null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            return null;
        return tokens.Create(user);
    }
}
