
using ChampionsLeagueSimulatorAPI;
using ChampionsLeagueSimulatorAPI.Data;
using ChampionsLeagueSimulatorAPI.Entities;
using ChampionsLeagueSimulatorAPI.Security;
using ChampionsLeagueSimulatorAPI.Services;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// DATABASE CONNECTION
// ==========================================

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "The DefaultConnection connection string is missing.");

// ==========================================
// JWT CONFIGURATION
// ==========================================

var jwtKeySetting = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "Jwt:Key is missing.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "Jwt:Issuer is missing.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "Jwt:Audience is missing.");

byte[] jwtKeyBytes;

try
{
    jwtKeyBytes = Convert.FromBase64String(jwtKeySetting);
}
catch (FormatException)
{
    throw new InvalidOperationException(
        "Jwt:Key must be a valid Base64-encoded value.");
}

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "The JWT signing key must contain at least 32 bytes.");
}

// ==========================================
// CONTROLLERS
// ==========================================

builder.Services.AddControllers();

builder.Services.AddHttpContextAccessor();

// ==========================================
// APPLICATION SERVICES
// ==========================================

builder.Services.AddSingleton<ClientAddress>();
builder.Services.AddSingleton<LoginAttemptLimiter>();

builder.Services.AddScoped<TableService>();
builder.Services.AddScoped<DrawService>();
builder.Services.AddScoped<SimulationService>();
builder.Services.AddScoped<CompetitionService>();
builder.Services.AddScoped<MatchEngineService>();

// ==========================================
// KNOCKOUT SERVICES
// ==========================================

builder.Services.AddScoped<KnockoutDrawService>();
builder.Services.AddScoped<KnockoutSimulationService>();
builder.Services.AddScoped<KnockoutBatchSimulationService>();

// ==========================================
// BREVO TRANSACTIONAL EMAIL
// ==========================================

builder.Services.AddHttpClient<BrevoEmailService>();

// ==========================================
// POSTGRESQL DATABASE
// ==========================================

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(
        connectionString,
        npgsqlOptions =>
        {
            npgsqlOptions.MigrationsAssembly(
                typeof(AppDbContext).Assembly.GetName().Name);
        });
});

// ==========================================
// PASSWORD HASHING
// ==========================================

builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>>();

// ==========================================
// JWT AUTHENTICATION
// ==========================================

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata =
            !builder.Environment.IsDevelopment();

        options.SaveToken = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey =
                    new SymmetricSecurityKey(jwtKeyBytes),

                ValidateLifetime = true,

                RequireExpirationTime = true,
                RequireSignedTokens = true,

                ValidAlgorithms =
                    new[] { SecurityAlgorithms.HmacSha256 },

                ClockSkew = TimeSpan.FromMinutes(1),

                NameClaimType = ClaimTypes.Name,
                RoleClaimType = ClaimTypes.Role
            };

        // ======================================
        // DATABASE-BACKED JWT VALIDATION
        // ======================================

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdValue = context.Principal?
                    .FindFirstValue(ClaimTypes.NameIdentifier);

                var tokenRole = context.Principal?
                    .FindFirstValue(ClaimTypes.Role);

                var tokenVersionValue = context.Principal?
                    .FindFirstValue("security_version");

                // Validate required JWT claims.
                if (!Guid.TryParse(
                        userIdValue,
                        out var userId) ||
                    string.IsNullOrWhiteSpace(tokenRole) ||
                    !int.TryParse(
                        tokenVersionValue,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var tokenVersion) ||
                    tokenVersion < 1)
                {
                    context.Fail("Invalid account claims.");
                    return;
                }

                var db = context.HttpContext.RequestServices
                    .GetRequiredService<AppDbContext>();

                // Retrieve the current account state.
                var account = await db.Users
                    .AsNoTracking()
                    .Where(user => user.Id == userId)
                    .Select(user => new
                    {
                        user.Role,
                        user.IsSuspended,
                        user.IsEmailVerified,
                        user.SecurityVersion
                    })
                    .SingleOrDefaultAsync(
                        context.HttpContext.RequestAborted);

                // Reject deleted, suspended, unverified,
                // role-changed or revoked accounts.
                if (account is null ||
                    account.IsSuspended ||
                    !account.IsEmailVerified ||
                    !string.Equals(
                        account.Role,
                        tokenRole,
                        StringComparison.Ordinal) ||
                    account.SecurityVersion != tokenVersion)
                {
                    context.Fail(
                        "Account access has changed or session was revoked.");
                }
            }
        };
    });

// ==========================================
// AUTHORIZATION
// ==========================================

// Every endpoint requires a signed-in user unless it
// explicitly opts out with [AllowAnonymous].
builder.Services
    .AddAuthorizationBuilder()
    .SetFallbackPolicy(
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build());

// ==========================================
// CORS CONFIGURATION
// ==========================================

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "Cors:AllowedOrigins must contain at least one origin.");
}

foreach (var origin in allowedOrigins)
{
    if (!Uri.TryCreate(
            origin,
            UriKind.Absolute,
            out var uri) ||
        (uri.Scheme != Uri.UriSchemeHttp &&
         uri.Scheme != Uri.UriSchemeHttps) ||
        uri.AbsolutePath != "/" ||
        !string.IsNullOrEmpty(uri.Query) ||
        !string.IsNullOrEmpty(uri.Fragment) ||
        !string.IsNullOrEmpty(uri.UserInfo) ||
        origin.EndsWith("/"))
    {
        throw new InvalidOperationException(
            $"Invalid CORS origin: {origin}");
    }

    if (!builder.Environment.IsDevelopment() &&
        uri.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException(
            "Production CORS origins must use HTTPS.");
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// ==========================================
// AUTHENTICATION RATE LIMITING
// ==========================================

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    // SIGNED-IN USERS: 300 requests per minute per account
    options.GlobalLimiter =
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            var userId = GetUserId(context);

            return userId is null
                ? RateLimitPartition.GetNoLimiter("anonymous")
                : RateLimitPartition.GetFixedWindowLimiter(
                    userId,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 300,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
        });

    // CHANGE PASSWORD: 5 requests per 15 minutes per account
    options.AddPolicy("account-password", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetUserId(context) ??
                GetClientPartition(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // LOGIN: 5 requests per minute
    options.AddPolicy("auth-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetClientPartition(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // REGISTER: 3 requests per 10 minutes
    options.AddPolicy("auth-register", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetClientPartition(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // VERIFY EMAIL: 10 requests per 10 minutes
    options.AddPolicy("auth-verify", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetClientPartition(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // RESEND CODE: 3 requests per 10 minutes
    options.AddPolicy("auth-resend", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: GetClientPartition(context),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// ==========================================
// CLIENT RATE LIMIT PARTITION
// ==========================================

// Uses the address forwarded by the Next.js server when it
// presents Proxy:SharedSecret, otherwise the connection IP.

static string GetClientPartition(HttpContext context)
{
    return context.RequestServices
        .GetRequiredService<ClientAddress>()
        .GetPartitionKey(context);
}

static string? GetUserId(HttpContext context)
{
    return context.User.FindFirstValue(
        ClaimTypes.NameIdentifier);
}

// ==========================================
// HEALTH CHECKS
// ==========================================

builder.Services.AddHealthChecks();

// ==========================================
// SWAGGER CONFIGURATION
// ==========================================

// Development only, so production never loads Swagger.
if (builder.Environment.IsDevelopment())
{
    SwaggerSetup.AddServices(builder.Services);
}

// ==========================================
// TEAM LOGO UPLOAD DIRECTORY
// ==========================================

var webRootPath = Path.Combine(
    builder.Environment.ContentRootPath,
    "wwwroot");

Directory.CreateDirectory(webRootPath);

Directory.CreateDirectory(
    Path.Combine(
        webRootPath,
        "uploads",
        "team-logos"));

// ==========================================
// BUILD APPLICATION
// ==========================================

var app = builder.Build();

// Resolve now so an invalid secret stops startup.
if (!app.Services.GetRequiredService<ClientAddress>()
        .IsProxyTrustConfigured &&
    !app.Environment.IsDevelopment())
{
    app.Logger.LogWarning(
        "{Setting} is not set. All visitors arriving through the " +
        "frontend share one login and registration rate limit.",
        ClientAddress.SecretSetting);
}

// ==========================================
// GLOBAL EXCEPTION HANDLING
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errorApp =>
    {
        errorApp.Run(async context =>
        {
            context.Response.StatusCode =
                StatusCodes.Status500InternalServerError;

            context.Response.ContentType =
                "application/problem+json";

            await context.Response.WriteAsJsonAsync(
                new
                {
                    title = "Internal Server Error",
                    status = 500,
                    detail = "An unexpected error occurred."
                });
        });
    });

    app.UseHsts();
}

// ==========================================
// SECURITY HEADERS
// ==========================================

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        context.Response.Headers["X-Frame-Options"] =
            "DENY";

        context.Response.Headers["Referrer-Policy"] =
            "strict-origin-when-cross-origin";

        return Task.CompletedTask;
    });

    await next(context);
});

// ==========================================
// SWAGGER - DEVELOPMENT ONLY
// ==========================================

if (app.Environment.IsDevelopment())
{
    SwaggerSetup.Use(app);
}

// ==========================================
// HTTPS REDIRECTION
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// ==========================================
// STATIC FILES
// ==========================================

app.UseStaticFiles();

// ==========================================
// ROUTING
// ==========================================

app.UseRouting();

// ==========================================
// CORS
// ==========================================

app.UseCors("Frontend");

// ==========================================
// AUTHENTICATION
// ==========================================

app.UseAuthentication();

// ==========================================
// RATE LIMITING
// ==========================================

// Runs after authentication so limits can apply per account.
app.UseRateLimiter();

// ==========================================
// AUTHORIZATION
// ==========================================

app.UseAuthorization();

// ==========================================
// HEALTH CHECK ENDPOINT
// ==========================================

app.MapHealthChecks("/health").AllowAnonymous();

// ==========================================
// API CONTROLLERS
// ==========================================

app.MapControllers();

// ==========================================
// RUN APPLICATION
// ==========================================

app.Run();
