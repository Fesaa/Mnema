using System.Threading;
using System.Threading.Tasks;

namespace Mnema.API.Auth;

public enum PasswordResetResult
{
    Success,
    InvalidKey,
    WeakPassword,
}

public interface IPasswordService
{
    string HashPassword(string password);
    Task<bool> VerifyHashedPassword(string password);
    Task RequestResetAsync(CancellationToken ct = default);
    Task<PasswordResetResult> ResetPasswordAsync(string resetKey, string password, CancellationToken ct = default);
}
