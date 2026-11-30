using Duende.IdentityServer.EntityFramework.DbContexts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.IdentityServer;
using Platform.IdentityServer.Data;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// ---- ОКРЕМА база IdentityServerDb (ізоляція безпеки від бізнес-сервісів); рядок передає AppHost ----
var connectionString = builder.Configuration.GetConnectionString("IdentityServerDb")
    ?? throw new InvalidOperationException("Connection string 'IdentityServerDb' is missing");
var migrationsAssembly = typeof(Program).Assembly.GetName().Name;

builder.Services.AddDbContext<ApplicationDbContext>(o =>
    o.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly)));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// ---- Duende IdentityServer: ASP.NET Identity + EF-сховища конфігурації та операційних даних ----
var authority = builder.Configuration["IdentityServer:Authority"];
builder.Services.AddIdentityServer(options =>
    {
        if (!string.IsNullOrWhiteSpace(authority)) options.IssuerUri = authority;   // стабільний issuer: за ним мікросервіси вибирають схему
        options.EmitStaticAudienceClaim = false;
        options.LicenseKey = builder.Configuration["Duende:LicenseKey"];            // Community Edition; без ключа працює в development-режимі
    })
    .AddAspNetIdentity<ApplicationUser>()
    .AddConfigurationStore(options =>
        options.ConfigureDbContext = b => b.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly)))
    .AddOperationalStore(options =>
        options.ConfigureDbContext = b => b.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly)));

builder.Services.AddControllersWithViews();

var app = builder.Build();
app.MapDefaultEndpoints();

if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name != "ef")   // не виконувати під час dotnet ef
    await using (var scope = app.Services.CreateAsyncScope())
    await DatabaseBootstrap.InitializeAsync(scope.ServiceProvider, app.Logger);

app.UseStaticFiles();
app.UseRouting();
app.UseIdentityServer();
app.UseAuthorization();
app.MapGet("/", () => Results.Text("Wearcast IdentityServer. Discovery: /.well-known/openid-configuration"));
app.MapDefaultControllerRoute();
app.Run();
