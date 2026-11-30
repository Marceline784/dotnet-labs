using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Platform.IdentityServer.Data;

namespace Platform.IdentityServer.Controllers;

public class LoginViewModel
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <summary>Мінімальний UI входу для Authorization Code Flow: /connect/authorize перенаправляє сюди, після входу повертає на returnUrl.</summary>
public class AccountController(
    SignInManager<ApplicationUser> signInManager,
    IIdentityServerInteractionService interaction) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        var result = await signInManager.PasswordSignInAsync(model.Username, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            if (interaction.IsValidReturnUrl(model.ReturnUrl)) return Redirect(model.ReturnUrl!);
            return Redirect("~/");
        }
        ModelState.AddModelError("", result.IsLockedOut ? "Account is locked" : "Invalid username or password");
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Logout(string? logoutId)
    {
        var context = await interaction.GetLogoutContextAsync(logoutId);
        await signInManager.SignOutAsync();
        if (!string.IsNullOrEmpty(context?.PostLogoutRedirectUri)) return Redirect(context.PostLogoutRedirectUri);
        return View("LoggedOut");
    }
}
