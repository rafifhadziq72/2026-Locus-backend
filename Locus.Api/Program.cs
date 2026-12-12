using System.Text;
using Locus.Api.Data;
using Locus.Api.Data.Seeders;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);
var allowFrontend = "_allowFrontend";

var allowedOriginsRaw = builder.Configuration["ALLOWED_ORIGINS"];
var allowedOrigins = string.IsNullOrWhiteSpace(allowedOriginsRaw)
    ? new[] { "http://localhost:5173" }
    : allowedOriginsRaw
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(origin => origin.TrimEnd('/'))
        .Where(origin => !string.IsNullOrEmpty(origin))
        .ToArray();

var rawConnectionString =
    builder.Configuration["DATABASE_URL"]
    ?? builder.Configuration.GetConnectionString("DefaultConnection");
var connectionString = NormalizeConnectionString(rawConnectionString);

builder
    .Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter()
        );
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        name: allowFrontend,
        policy =>
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
    );
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString)
);

// Identity configuration remains for DB consistency
builder
    .Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.Password.RequireDigit = false;
        options.Password.RequiredLength = 4;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Locus API", Version = "v1" });
});

var app = builder.Build();

var enableSwagger =
    app.Environment.IsDevelopment()
    || string.Equals(
        builder.Configuration["ENABLE_SWAGGER"],
        "true",
        StringComparison.OrdinalIgnoreCase
    );

if (enableSwagger)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Locus API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseCors(allowFrontend);

// AUTHENTICATION BYPASS: Commented out to allow public access to Web views
// app.UseAuthentication();
// app.UseAuthorization();

if (!app.Environment.IsDevelopment() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PORT")))
{
    app.UseHttpsRedirection();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        context.Database.Migrate();
        // FIXED: Using your actual method name "SeedRooms"
        DatabaseSeeder.SeedRooms(context);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while migrating or seeding the database.");
    }
}

app.Run();

static string? NormalizeConnectionString(string? raw)
{
    if (string.IsNullOrWhiteSpace(raw))
    {
        return raw;
    }

    if (
        !raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
        && !raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
    )
    {
        return raw;
    }

    var uri = new Uri(raw);
    var csb = new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.Port > 0 ? uri.Port : 5432,
        Database = uri.AbsolutePath.TrimStart('/'),
    };

    if (!string.IsNullOrEmpty(uri.UserInfo))
    {
        var userInfoParts = uri.UserInfo.Split(':', 2);
        csb.Username = Uri.UnescapeDataString(userInfoParts[0]);
        if (userInfoParts.Length > 1)
        {
            csb.Password = Uri.UnescapeDataString(userInfoParts[1]);
        }
    }

    var sslMode = Npgsql.SslMode.Require;
    if (!string.IsNullOrEmpty(uri.Query))
    {
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && string.Equals(kv[0], "sslmode", StringComparison.OrdinalIgnoreCase))
            {
                var modeValue = Uri.UnescapeDataString(kv[1]);
                if (string.Equals(modeValue, "disable", StringComparison.OrdinalIgnoreCase))
                {
                    sslMode = Npgsql.SslMode.Disable;
                }
                else if (string.Equals(modeValue, "require", StringComparison.OrdinalIgnoreCase))
                {
                    sslMode = Npgsql.SslMode.Require;
                }
            }
        }
    }

    csb.SslMode = sslMode;
    return csb.ConnectionString;
}
