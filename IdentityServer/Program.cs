using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using softvertical.tempoint.IdentityServer.Data;
using softvertical.tempoint.IdentityServer.Models;

var builder = WebApplication.CreateBuilder(args);

// Razor Pages + MVC for controller views
builder.Services.AddRazorPages();
builder.Services.AddControllersWithViews();

// DbContext (AuthDb)
builder.Services.AddDbContext<AuthDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("AuthDb"));
    options.UseOpenIddict();
});

// ASP.NET Core Identity
builder.Services
    .AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddDefaultTokenProviders()
    .AddSignInManager();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/account/login";
    o.LogoutPath = "/account/logout";
});

// Email sender (dev writes .eml to disk)
builder.Services.Configure<softvertical.tempoint.IdentityServer.Services.EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<softvertical.tempoint.IdentityServer.Services.IEmailSender, softvertical.tempoint.IdentityServer.Services.DevFileEmailSender>();
// Claims factory to include role claims in tokens
builder.Services.AddScoped<Microsoft.AspNetCore.Identity.IUserClaimsPrincipalFactory<softvertical.tempoint.IdentityServer.Models.AppUser>, softvertical.tempoint.IdentityServer.Services.AppUserClaimsPrincipalFactory>();

// OpenIddict
builder.Services.AddOpenIddict()
    .AddCore(o =>
    {
        o.UseEntityFrameworkCore().UseDbContext<AuthDbContext>();
    })
    .AddServer(o =>
    {
        o.SetAuthorizationEndpointUris("/connect/authorize")
         .SetTokenEndpointUris("/connect/token")
         .SetUserinfoEndpointUris("/connect/userinfo");

        o.AllowAuthorizationCodeFlow().RequireProofKeyForCodeExchange();

        o.RegisterScopes(OpenIddictConstants.Scopes.OpenId,
                         OpenIddictConstants.Scopes.Profile,
                         OpenIddictConstants.Scopes.Email,
                         OpenIddictConstants.Scopes.Roles);

        o.UseAspNetCore()
            .EnableAuthorizationEndpointPassthrough()
            .EnableTokenEndpointPassthrough()
            .EnableUserinfoEndpointPassthrough();

        o.AddDevelopmentEncryptionCertificate()
         .AddDevelopmentSigningCertificate();
    })
    .AddValidation(o =>
    {
        o.UseLocalServer();
        o.UseAspNetCore();
    });

// External IdP: ADFS (placeholder)
builder.Services.AddAuthentication()
    .AddOpenIdConnect("ADFS", options =>
    {
        options.Authority = builder.Configuration["ExternalIdP:Authority"] ?? "https://adfs.example.local/adfs";
        options.MetadataAddress = builder.Configuration["ExternalIdP:Metadata"] ?? "https://adfs.example.local/adfs/.well-known/openid-configuration";
        options.ClientId = builder.Configuration["ExternalIdP:ClientId"] ?? "adfs-client-id";
        options.ClientSecret = builder.Configuration["ExternalIdP:ClientSecret"] ?? "adfs-client-secret";
        options.ResponseType = "code";
        options.SaveTokens = true;
        options.CallbackPath = "/signin-oidc-adfs";
        options.GetClaimsFromUserInfoEndpoint = true;
    });

var app = builder.Build();

// Auto-migrate + seed client and roles/users
await SeedAsync(app.Services);

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapControllers();

app.Run();

static async Task SeedAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    await db.Database.MigrateAsync();

    var appManager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
    var clientId = "tempoint-web";
    if (await appManager.FindByClientIdAsync(clientId) is null)
    {
        await appManager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientSecret = "dev-secret",
            DisplayName = "TEMPoint WebApp",
            ConsentType = OpenIddictConstants.ConsentTypes.Explicit,
            RedirectUris = { new Uri("https://localhost:7002/signin-oidc") },
            PostLogoutRedirectUris = { new Uri("https://localhost:7002/signout-callback-oidc") },
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                OpenIddictConstants.Permissions.ResponseTypes.Code,
                OpenIddictConstants.Permissions.Scopes.Email,
                OpenIddictConstants.Permissions.Scopes.Profile,
                OpenIddictConstants.Permissions.Scopes.Roles
            },
            Requirements = { OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange }
        });
    }

    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    if (!await roleManager.RoleExistsAsync(Roles.Admin)) await roleManager.CreateAsync(new IdentityRole(Roles.Admin));
    if (!await roleManager.RoleExistsAsync(Roles.User))  await roleManager.CreateAsync(new IdentityRole(Roles.User));

    var admin = await userManager.FindByEmailAsync("admin@tempoint.local");
    if (admin is null)
    {
        admin = new AppUser { UserName = "admin", Email = "admin@tempoint.local", EmailConfirmed = true };
        await userManager.CreateAsync(admin, "Passw0rd!123");
        await userManager.AddToRoleAsync(admin, Roles.Admin);
    }
}
