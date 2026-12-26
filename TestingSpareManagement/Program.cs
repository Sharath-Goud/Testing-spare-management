using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;
using TestingSpareManagement.Data;
using TestingSpareManagement.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    );
});

builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";

        options.ExpireTimeSpan = TimeSpan.FromDays(3650);

        // Refresh authentication ticket while the user is active.
        options.SlidingExpiration = true;

        options.Events = new CookieAuthenticationEvents
        {
            OnRedirectToLogin = context =>
            {
                context.Response.Redirect("/Account/Login");
                return Task.CompletedTask;
            },

            OnRedirectToAccessDenied = context =>
            {
                context.Response.Redirect("/Account/Login");
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddControllersWithViews();

builder.Services.AddDistributedMemoryCache();

builder.Services.AddMemoryCache();

builder.Services.AddHostedService<LowStockEmailBackgroundService>();

builder.Services.AddHttpClient<ExchangeRateService>();

builder.Services.AddSession(options =>
{
    // Long idle timeout; no short inactivity logout.
    options.IdleTimeout = TimeSpan.FromDays(3650);

    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

QuestPDF.Settings.License = LicenseType.Community;

var fontPath = Path.Combine(
    AppContext.BaseDirectory,
    "wwwroot",
    "fonts",
    "Roboto-Regular.ttf");

if (File.Exists(fontPath))
{
    FontManager.RegisterFont(File.OpenRead(fontPath));
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseSession();

app.UseAuthentication();

app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        // Role stored during successful login
        var sessionRole = context.Session.GetString("Role");

        // Role stored in authentication cookie
        var cookieRole = context.User.FindFirst(
            ClaimTypes.Role)?.Value;

        // Logout if role is missing
        // or if Admin/Employee roles do not match
        if (string.IsNullOrWhiteSpace(sessionRole) ||
            string.IsNullOrWhiteSpace(cookieRole) ||
            !string.Equals(
                sessionRole.Trim(),
                cookieRole.Trim(),
                StringComparison.OrdinalIgnoreCase))
        {
            await context.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);

            context.Session.Clear();

            context.Response.Redirect("/Account/Login");

            return;
        }
    }

    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}"
);

app.Run();
