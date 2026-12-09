using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Services;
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
}
