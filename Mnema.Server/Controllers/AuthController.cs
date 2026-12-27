using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Auth;
using Mnema.Server.Extensions;

namespace Mnema.Server.Controllers;

public class AuthController(IPasswordService passwordService) : BaseApiController
{
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login()
    {
        var form = await Request.ReadFormAsync();
        if (!form.TryGetValue("password", out var password))
        {
            return Redirect("/login?error=invalid_password");
        }

        if (!await passwordService.VerifyHashedPassword(password.FirstOrDefault() ?? string.Empty))
        {
            return Redirect("/login?error=invalid_password");
        }

        await HttpContext.SignInWithAllRolesAsync();

        return Redirect("/");
    }

    [AllowAnonymous]
    [HttpGet("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        return Redirect("/");
    }

    [AllowAnonymous]
    [HttpGet("request-reset")]
    public async Task<IActionResult> RequestPasswordReset()
    {
        await passwordService.RequestResetAsync(HttpContext.RequestAborted);

        return Redirect("/reset");
    }

    [AllowAnonymous]
    [HttpPost("reset")]
    public async Task<IActionResult> ResetPassword()
    {
        var ct = HttpContext.RequestAborted;
        var form = await Request.ReadFormAsync(ct);

        var result = await passwordService.ResetPasswordAsync(
            form["resetKey"].ToString(), form["password"].ToString(), ct);

        switch (result)
        {
            case PasswordResetResult.InvalidKey:
                return Redirect("/reset?error=invalid_key");
            case PasswordResetResult.WeakPassword:
                return Redirect("/reset?error=weak");
        }

        await HttpContext.SignInWithAllRolesAsync();

        return Redirect("/");
    }
}
