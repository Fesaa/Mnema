using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.Internal;
using Mnema.Server.Helpers;
using Mnema.Server.Middleware;

namespace Mnema.Server.Extensions;

public static class AuthenticationExtensions
{
    private const string DynamicHybrid = nameof(DynamicHybrid);
    private const string LegacyImportScansRole = "ImportScans";
    public const string NoAuthentication = nameof(NoAuthentication);

    /// <summary>
    /// Signs the current request in with the persistent auth cookie, granting every role
    /// </summary>
    public static Task SignInWithAllRolesAsync(this HttpContext context)
    {
        var identity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme);
        identity.AddClaims(Roles.AllRoles.Select(r => new Claim(ClaimTypes.Role, r)));

        return context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }

    public static IServiceCollection AddAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataProtection()
            .PersistKeysToDbContext<MnemaDataContext>()
            .AddCertificate(configuration)
            .SetApplicationName(BuildInfo.AppName);

        services.AddAuthorizationBuilder()
            .AddPolicy(Roles.Subscriptions)
            .AddPolicy(Roles.ManageSettings)
            .AddPolicy(Roles.ManagePages)
            .AddPolicy(Roles.HangFire)
            .AddPolicy(Roles.CreateDirectory)
            .AddPolicy(Roles.ManageExternalConnections)
            .AddPolicy(Roles.ImportRuns, LegacyImportScansRole);

        var noAuthEnabled = configuration.GetSection(NoAuthentication).Get<bool>();
        if (noAuthEnabled)
        {
            services.AddAuthentication(NoAuthAuthenticationSchemeOptions.SchemeName)
                .AddScheme<NoAuthAuthenticationSchemeOptions, NoAuthAuthenticationHandler>(NoAuthAuthenticationSchemeOptions.SchemeName, null);

            return services;
        }

        var auth = services.AddAuthentication(DynamicHybrid);

        auth.AddPolicyScheme(DynamicHybrid, DynamicHybrid, options =>
        {
            options.ForwardDefaultSelector = ctx =>
            {
                if (ctx.Request.Query.ContainsKey(AuthKeyAuthenticationSchemeOptions.AuthKeyQueryKey))
                {
                    return AuthKeyAuthenticationSchemeOptions.SchemeName;
                }

                return CookieAuthenticationDefaults.AuthenticationScheme;
            };
        });

        auth.AddScheme<AuthKeyAuthenticationSchemeOptions, AuthKeyAuthenticationHandler>(AuthKeyAuthenticationSchemeOptions.SchemeName, null);

        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<ITicketStore>((options, store) =>
            {
                options.Cookie.Name = "Mnema.Auth";
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.SlidingExpiration = true;
                options.SessionStore = store;
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;

                options.Events.OnRedirectToLogin = ctx =>
                {
                    if (ctx.Request.Path.StartsWithSegments("/api"))
                    {
                        ctx.Response.StatusCode = 401;
                        return Task.CompletedTask;
                    }

                    ctx.Response.Redirect(ctx.RedirectUri);
                    return Task.CompletedTask;
                };
            });

        auth.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme);

        return services;
    }

    private static AuthorizationBuilder AddPolicy(this AuthorizationBuilder builder, string roleName, params string[] legacyRoleNames)
    {
        string[] names = [roleName, .. legacyRoleNames];

        return builder.AddPolicy(roleName, policy =>
            policy.RequireRole(names.SelectMany(n => new[] { n, n.ToLower(), n.ToUpper() }).Distinct()));
    }

    private static IDataProtectionBuilder AddCertificate(this IDataProtectionBuilder builder, IConfiguration configuration)
    {
        if (EF.IsDesignTime) return builder;

        var custom = configuration["DataProtection:CertificatePath"];
        var storage = configuration["Application:PersistentStorage"]!;

        X509Certificate2 cert;
        if (string.IsNullOrEmpty(custom))
        {
            Directory.CreateDirectory(storage);
            cert = CertificateHelper.LoadOrCreateX509Certificate2(Path.Join(storage, "Mnema.DataProtection.pfx"));
        }
        else
        {
            cert = X509CertificateLoader.LoadPkcs12FromFile(custom, configuration["DataProtection:CertificatePassword"]);
        }

        return builder.ProtectKeysWithCertificate(cert);
    }
}
