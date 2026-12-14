using System.Security.Claims;
using System.Xml.Linq;
using HospitalManagement.App.Security;
using HospitalManagement.Data;
using HospitalManagement.Data.DataManagers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
var connection = builder.Configuration.GetConnectionString("HospitalDBContext") ??
    XDocument.Load(Path.Combine(builder.Environment.ContentRootPath, "../HospitalManagement.App/App.config"))
        .Descendants("add").Single(x => (string?)x.Attribute("name") == "HospitalDBContext")
        .Attribute("connectionString")!.Value;

builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://localhost:5186");
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
services.AddDbContext<HospitalDbContext>(o => o.UseSqlServer(connection), ServiceLifetime.Transient);
services.AddScoped<IUserDataManager, UserDataManager>();
services.AddScoped<ISessionService, SessionService>();
services.AddScoped<IAuthorizationService, AuthorizationService>();
services.AddScoped<IUserAccountService, UserAccountService>();
services.AddSingleton<IPasswordHasher, PasswordHasher>();
services.AddTransient<PatientDataManager>();
services.AddTransient<DoctorDataManager>();
services.AddScoped<Func<HospitalManagement.Data.DataModels.UserModel?>>(sp =>
    () => sp.GetRequiredService<ISessionService>().CurrentUser);
services.AddTransient<AppointmentDataManager>();
services.AddScoped<IPatientDataManager, AuthorizedPatientDataManager>();
services.AddScoped<IDoctorDataManager, AuthorizedDoctorDataManager>();
services.AddScoped<IAppointmentDataManager, AuthorizedAppointmentDataManager>();
services.AddAuthorization();
services.AddAuthentication("Hospital").AddCookie("Hospital", options =>
{
    options.Cookie.Name = "Hospital.Web";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(15);
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = async ctx =>
    {
        var scope = ctx.HttpContext.RequestServices;
        var user = await scope.GetRequiredService<IUserDataManager>().GetByIdAsync(
            int.Parse(ctx.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!));
        if (user is not { IsActive: true } || user.LockedUntilUtc > DateTime.UtcNow ||
            user.PasswordSalt != ctx.Principal!.FindFirstValue("version"))
            ctx.RejectPrincipal();
        else scope.GetRequiredService<ISessionService>().Start(user);
    };
});

var app = builder.Build();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (ctx.Request.Host.Host != "localhost" ||
        (ctx.Request.Method != "GET" && ctx.Request.Headers["X-Hospital"] != "1"))
    {
        ctx.Response.StatusCode = 403;
        return;
    }
    try { await next(); }
    catch (UnauthorizedAccessException) { ctx.Response.StatusCode = 403; }
    catch (Exception) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = 500;
        await ctx.Response.WriteAsync("Request failed. Check the database connection and try again.");
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapPost("/login", async (Login input, HttpContext ctx, IUserDataManager users, IPasswordHasher hasher) =>
{
    var user = await users.GetByUsernameAsync(input.Username.Trim());
    if (user is not { IsActive: true } || user.LockedUntilUtc > DateTime.UtcNow)
        return Results.Unauthorized();
    if (!hasher.Verify(input.Password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
    {
        if (++user.FailedLoginAttempts >= 5)
        {
            user.LockedUntilUtc = DateTime.UtcNow.AddMinutes(15);
            user.FailedLoginAttempts = 0;
        }
        await users.SaveChangesAsync();
        return Results.Unauthorized();
    }
    user.FailedLoginAttempts = 0;
    user.LockedUntilUtc = null;
    user.LastLoginUtc = DateTime.UtcNow;
    await users.SaveChangesAsync();
    await ctx.SignInAsync("Hospital", new ClaimsPrincipal(new ClaimsIdentity(new Claim[] {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()), new("version", user.PasswordSalt)
    }, "Hospital")));
    return Results.NoContent();
});
app.MapPost("/logout", (HttpContext ctx) => ctx.SignOutAsync("Hospital"));
app.MapGroup("/api").RequireAuthorization().MapHospital();
app.Run();

record Login(string Username, string Password);
