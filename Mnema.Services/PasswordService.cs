using System;
using System.IO;
using System.IO.Abstractions;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Mnema.API.Auth;
using Mnema.API.Settings;
using Mnema.Common.Exceptions;
using Mnema.Models.Internal;

namespace Mnema.Services;

internal sealed class DummyUser;

public class PasswordService(
    ILogger<PasswordService> logger,
    ISettingsService settingsService,
    IFileSystem fileSystem,
    ApplicationConfiguration configuration
    ): IPasswordService
{
    private readonly PasswordHasher<DummyUser> _passwordHasher = new();
    private const string FileName = "password-reset.key";
    private const int MinPasswordLength = 8;

    public string HashPassword(string password)
    {
        return _passwordHasher.HashPassword(new DummyUser(), password);
    }

    public async Task<bool> VerifyHashedPassword(string password)
    {
        var passwordHash = await settingsService.GetSettingAsync(ServerSettingKeys.Password);
        if (string.IsNullOrEmpty(password))
            throw new BadRequestException();

        var result = _passwordHasher.VerifyHashedPassword(new DummyUser(), passwordHash, password);
        if (result is PasswordVerificationResult.SuccessRehashNeeded)
        {
            var newHash = _passwordHasher.HashPassword(new DummyUser(), password);
            await settingsService.SetSettingAsync(ServerSettingKeys.Password, newHash);
        }

        return result is PasswordVerificationResult.SuccessRehashNeeded or PasswordVerificationResult.Success;
    }

    private string KeyPath => Path.Join(configuration.PersistentStorage, FileName);

    public async Task RequestResetAsync(CancellationToken ct = default)
    {
        if (await ReadKeyAsync(ct) == null)
        {
            await WriteKeyAsync(ct);
        }

        logger.LogWarning("A password reset was requested, the reset key can be found in {Path}", fileSystem.Path.GetFullPath(KeyPath));
    }

    public async Task<PasswordResetResult> ResetPasswordAsync(string resetKey, string password, CancellationToken ct = default)
    {
        var expected = await ReadKeyAsync(ct);
        if (expected == null || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(resetKey.Trim()), Encoding.UTF8.GetBytes(expected)))
        {
            return PasswordResetResult.InvalidKey;
        }

        if (password.Length < MinPasswordLength) return PasswordResetResult.WeakPassword;

        fileSystem.File.Delete(KeyPath);
        await settingsService.SetSettingAsync(ServerSettingKeys.Password, HashPassword(password), ct);

        logger.LogInformation("The password has been reset");
        return PasswordResetResult.Success;
    }

    private async Task<string?> ReadKeyAsync(CancellationToken ct)
    {
        if (!fileSystem.File.Exists(KeyPath)) return null;

        var key = (await fileSystem.File.ReadAllTextAsync(KeyPath, ct)).Trim();
        return key.Length == 0 ? null : key;
    }

    private async Task WriteKeyAsync(CancellationToken ct)
    {
        fileSystem.Directory.CreateDirectory(configuration.PersistentStorage);

        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var tmp = $"{KeyPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = fileSystem.FileStream.New(tmp, options))
            {
                var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                await stream.WriteAsync(Encoding.UTF8.GetBytes(key + "\n"), ct);
            }

            fileSystem.File.Move(tmp, KeyPath, true);
        }
        finally
        {
            fileSystem.File.Delete(tmp);
        }
    }
}
