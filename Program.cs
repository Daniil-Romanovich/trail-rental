using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Store>(o => o.UseSqlite("Data Source=trail.db;Foreign Keys=True"));
builder.Services.AddAuthentication("session").AddCookie("session", o =>
{
    o.Cookie.Name = "Trail.Session";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Store>();
    db.Database.EnsureCreated();
    if (!db.Equipment.Any())
    {
        db.Equipment.AddRange(
            new Gear { Name="Тайга 3", Category="Палатка", Rate=850 },
            new Gear { Name="Алтай 65 л", Category="Рюкзак", Rate=420 },
            new Gear { Name="Полюс −5 °C", Category="Спальник", Rate=350 },
            new Gear { Name="Озеро 10’6", Category="Сапборд", Rate=1400 },
            new Gear { Name="Север 2", Category="Палатка", Rate=620 },
            new Gear { Name="Тундра 40 л", Category="Рюкзак", Rate=300 });
        db.SaveChanges();
    }
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

// Только учебные аккаунты. В демонстрации нет реальных платежей.
app.MapPost("/api/login", async (Login input, HttpContext ctx) =>
{
    string? role = (input.Username, input.Password) switch
    {
        ("admin","Admin123!") => "admin",
        ("manager","Manager123!") => "manager",
        ("daniil","Daniil123!") or ("anna","Anna123!") => "client",
        _ => null
    };
    if (role == null) return Results.Unauthorized();
    var identity = new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.Name,input.Username), new Claim(ClaimTypes.Role,role)
    }, "session");
    await ctx.SignInAsync("session", new ClaimsPrincipal(identity));
    return Results.Ok();
});
var api = app.MapGroup("/api").RequireAuthorization();
api.MapPost("/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync("session");
    return Results.Ok();
});
api.MapGet("/state", async (Store db, ClaimsPrincipal user) =>
{
    var name = user.Identity!.Name;
    var orders = db.Rentals.AsNoTracking();
    if (user.IsInRole("client")) orders = orders.Where(x => x.Customer == name);
    return Results.Ok(new {
        name, role = user.FindFirstValue(ClaimTypes.Role), today = Today(),
        gear = await db.Equipment.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
        busy = await db.Rentals.Where(x => x.Status == "reserved" || x.Status == "out")
            .Select(x => new { x.GearId, x.Start, x.End, x.Status }).ToListAsync(),
        rentals = await orders.OrderByDescending(x => x.Id).ToListAsync()
    });
});
api.MapPost("/gear", async (NewGear item, Store db) =>
{
    if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Category)
        || item.Name.Length > 60 || item.Category.Length > 40 || item.Rate is < 1 or > 100000)
        return Error("Проверьте название, категорию и цену от 1 до 100 000 ₽.");
    db.Equipment.Add(new Gear { Name=item.Name.Trim(), Category=item.Category.Trim(), Rate=item.Rate });
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization(p => p.RequireRole("admin"));

api.MapPost("/rentals", async (Booking input, Store db, ClaimsPrincipal user) =>
{
    var days = input.End.DayNumber - input.Start.DayNumber + 1;
    if (input.Start < Today() || days is < 1 or > 30)
        return Error("Выберите от 1 до 30 дней начиная с сегодняшнего дня.");
    // Проверка пересечений и создание заказа выполняются в одной транзакции.
    await using var tx = await db.Database.BeginTransactionAsync();
    var item = await db.Equipment.FindAsync(input.GearId);
    if (item == null) return Results.NotFound();
    var today = Today();
    if (await db.Rentals.AnyAsync(r => r.GearId == item.Id &&
        (r.Status == "reserved" || r.Status == "out") &&
        ((r.Start <= input.End && input.Start <= r.End) || (r.Status == "out" && r.End < today))))
        return Results.Conflict("Снаряжение занято. Выберите другие даты.");
    db.Rentals.Add(new Rental { GearId=item.Id, Customer=user.Identity!.Name!,
        Start=input.Start, End=input.End, Total=days*item.Rate });
    await db.SaveChangesAsync();
    await tx.CommitAsync();
    return Results.Ok();
}).RequireAuthorization(p => p.RequireRole("client"));

api.MapPost("/rentals/{id:int}/{action}", async (int id, string action, Store db, ClaimsPrincipal user) =>
{
    await using var tx = await db.Database.BeginTransactionAsync();
    var r = await db.Rentals.FindAsync(id);
    if (r == null) return Results.NotFound();
    var client = user.IsInRole("client");
    if (client && (action != "cancel" || r.Customer != user.Identity!.Name)) return Results.Forbid();
    switch (action, r.Status)
    {
        case ("cancel","reserved"): r.Status="cancelled"; break;
        case ("issue","reserved"):
            if (Today() < r.Start || Today() > r.End) return Error("Выдача возможна только в период брони.");
            if (await db.Rentals.AnyAsync(x => x.GearId == r.GearId && x.Status == "out"))
                return Results.Conflict("Предыдущий клиент ещё не вернул снаряжение.");
            r.Status="out";
            r.PaidAt=DateTime.UtcNow;
            break;
        case ("return","out"): r.Status="returned"; break;
        default: return Results.Conflict("Операция недоступна для текущего статуса.");
    }
    await db.SaveChangesAsync();
    await tx.CommitAsync();
    return Results.Ok();
});
app.Run();
static DateOnly Today() => DateOnly.FromDateTime(DateTime.Today);
static IResult Error(string message) => Results.BadRequest(message);
