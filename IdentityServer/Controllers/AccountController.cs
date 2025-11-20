using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using softvertical.tempoint.IdentityServer.Models;

namespace softvertical.tempoint.IdentityServer.Controllers;

[Route("account")]
public class AccountController : Controller
{
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;
    private readonly IConfiguration _config;
    private readonly softvertical.tempoint.IdentityServer.Services.IEmailSender _email;

    public AccountController(UserManager<AppUser> um, SignInManager<AppUser> sm, IConfiguration config, softvertical.tempoint.IdentityServer.Services.IEmailSender email)
    {
        _userManager = um;
        _signInManager = sm;
        _config = config;
        _email = email;
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
        => View("~/Pages/Account/Login.cshtml", new LoginVm { ReturnUrl = returnUrl ?? "/" });

    [HttpPost("login/identify")]
    public async Task<IActionResult> Identify(LoginVm vm)
    {
        var user = await _userManager.FindByNameAsync(vm.UserName ?? string.Empty)
                   ?? await _userManager.FindByEmailAsync(vm.UserName ?? string.Empty);

        if (user != null && !(await _userManager.GetLoginsAsync(user)).Any())
        {
            vm.IsLocalUser = true;
            return View("~/Pages/Account/LoginPassword.cshtml", vm);
        }

        var props = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(ExternalCallback), new { returnUrl = vm.ReturnUrl })!,
            Items = { { "returnUrl", vm.ReturnUrl ?? "/" }, { "scheme", "ADFS" } }
        };
        return Challenge(props, "ADFS");
    }

    [HttpPost("login/password")]
    public async Task<IActionResult> Password(LoginVm vm)
    {
        var user = await _userManager.FindByNameAsync(vm.UserName ?? string.Empty)
                   ?? await _userManager.FindByEmailAsync(vm.UserName ?? string.Empty);

        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "Credenciales no válidas.");
            return View("~/Pages/Account/Login.cshtml", new LoginVm { ReturnUrl = vm.ReturnUrl });
        }

        var result = await _signInManager.PasswordSignInAsync(user, vm.Password!, isPersistent: true, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            return LocalRedirect(vm.ReturnUrl ?? "/");
        }

        ModelState.AddModelError(string.Empty, "Credenciales no válidas.");
        vm.IsLocalUser = true;
        return View("~/Pages/Account/LoginPassword.cshtml", vm);
    }

    [HttpGet("externallogin-callback")]
    public async Task<IActionResult> ExternalCallback(string? returnUrl = null)
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null) return RedirectToAction(nameof(Login), new { returnUrl });

        var signInResult = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, true);
        if (signInResult.Succeeded) return LocalRedirect(returnUrl ?? "/");

        var email = info.Principal.FindFirstValue(ClaimTypes.Email)
                   ?? info.Principal.FindFirstValue("upn")
                   ?? info.Principal.Identity?.Name
                   ?? $"user-{Guid.NewGuid():N}@external";

        var user = await _userManager.FindByEmailAsync(email);
        if (user == null)
        {
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var create = await _userManager.CreateAsync(user);
            if (!create.Succeeded) return Forbid();
        }

        await _userManager.AddLoginAsync(user, info);
        await MapExternalGroupsToRolesAsync(user, info.Principal);
        await _signInManager.SignInAsync(user, isPersistent: true);
        return LocalRedirect(returnUrl ?? "/");
    }

    private async Task MapExternalGroupsToRolesAsync(AppUser user, ClaimsPrincipal principal)
    {
        var groups = principal.FindAll("groups").Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var admins = _config.GetSection("RoleMapping:ADGroups:Admins").Get<string[]>() ?? Array.Empty<string>();
        var users  = _config.GetSection("RoleMapping:ADGroups:Users").Get<string[]>()  ?? Array.Empty<string>();
        if (groups.Overlaps(admins))
        {
            if (!await _userManager.IsInRoleAsync(user, Models.Roles.Admin))
                await _userManager.AddToRoleAsync(user, Models.Roles.Admin);
        }
        if (!await _userManager.IsInRoleAsync(user, Models.Roles.User))
            await _userManager.AddToRoleAsync(user, Models.Roles.User);
    }

    [HttpGet("forgot")]
    public IActionResult Forgot(string? returnUrl = null) => View("~/Pages/Account/Forgot.cshtml", new ForgotVm { ReturnUrl = returnUrl ?? "/" });

    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotVm vm)
    {
        if (string.IsNullOrWhiteSpace(vm.UserNameOrEmail))
            return View("~/Pages/Account/Forgot.cshtml", vm);
        var user = await _userManager.FindByNameAsync(vm.UserNameOrEmail)
                   ?? await _userManager.FindByEmailAsync(vm.UserNameOrEmail);
        if (user != null)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var tokenEnc = System.Net.WebUtility.UrlEncode(token);
            var emailEnc = System.Net.WebUtility.UrlEncode(user.Email ?? user.UserName);
            var resetUrl = Url.ActionLink(nameof(Reset), values: new { email = emailEnc, token = tokenEnc, returnUrl = vm.ReturnUrl });
            var body = $"<p>Has solicitado restablecer tu contraseña.</p><p><a href=\"{resetUrl}\">Haz clic aquí para restablecerla</a></p>";
            await _email.SendAsync(user.Email ?? user.UserName!, "Restablecer contraseña TEMPoint", body);
        }
        return View("~/Pages/Account/ForgotConfirmation.cshtml");
    }

    [HttpGet("reset")]
    public IActionResult Reset(string email, string token, string? returnUrl = null)
        => View("~/Pages/Account/Reset.cshtml", new ResetVm { Email = email, Token = token, ReturnUrl = returnUrl ?? "/" });

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetVm vm)
    {
        var user = await _userManager.FindByEmailAsync(vm.Email) ?? await _userManager.FindByNameAsync(vm.Email);
        if (user == null)
            return View("~/Pages/Account/Reset.cshtml", vm);
        if (string.IsNullOrWhiteSpace(vm.NewPassword))
        {
            ModelState.AddModelError(nameof(vm.NewPassword), "La nueva contraseña es obligatoria.");
            return View("~/Pages/Account/Reset.cshtml", vm);
        }

        var result = await _userManager.ResetPasswordAsync(user, vm.Token, vm.NewPassword!);
        if (result.Succeeded)
            return Redirect(vm.ReturnUrl ?? "/");
        foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
        return View("~/Pages/Account/Reset.cshtml", vm);
    }
}

public class LoginVm
{
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? ReturnUrl { get; set; }
    public bool IsLocalUser { get; set; }
}

public class ForgotVm { public string? UserNameOrEmail { get; set; } public string? ReturnUrl { get; set; } }
public class ResetVm { public string Email { get; set; } = string.Empty; public string Token { get; set; } = string.Empty; public string? NewPassword { get; set; } public string? ReturnUrl { get; set; } }
