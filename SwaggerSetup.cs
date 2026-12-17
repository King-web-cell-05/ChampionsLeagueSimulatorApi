using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi;

namespace ChampionsLeagueSimulatorAPI;

/// <summary>Swagger registration. Call only in Development.</summary>
public static class SwaggerSetup
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "FootballSim API",

                Version = "v1",

                Description =
                    "FootballSim - UEFA Champions League " +
                    "Simulation and Competition Management API. " +
                    "Supports teams, competitions, league-phase " +
                    "fixtures, standings, knockout rounds, " +
                    "match simulation, and championship results."
            });

            // JWT BEARER SECURITY DEFINITION
            options.AddSecurityDefinition(
                JwtBearerDefaults.AuthenticationScheme,
                new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,

                    Description =
                        "Enter your JWT access token. " +
                        "Swagger will automatically add " +
                        "the Bearer prefix to requests."
                });

            // JWT SECURITY REQUIREMENT
            options.AddSecurityRequirement(document =>
                new OpenApiSecurityRequirement
                {
                    {
                        new OpenApiSecuritySchemeReference(
                            JwtBearerDefaults.AuthenticationScheme,
                            document
                        ),

                        new List<string>()
                    }
                });
        });
    }

    public static void Use(WebApplication app)
    {
        app.UseSwagger();

        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(
                "/swagger/v1/swagger.json",
                "FootballSim API v1");

            options.DocumentTitle =
                "FootballSim API Documentation";

            options.DisplayRequestDuration();
            options.EnableDeepLinking();
        });
    }
}
