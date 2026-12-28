using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Shared.Application.Constants;
using Shared.Application.Models;
using Shared.Application.Security;
using Shared.Web.Middleware;
using Shared.Web.Security;

namespace Shared.Web.Extensions;

/// <summary>
/// Hosting setup shared by every web API service: logging/tracing/metrics, controllers + JSON, Swagger,
/// JWT validation, CORS, rate limiting, HSTS and the middleware pipeline.
/// </summary>
public static class ServiceDefaultsExtensions
{
    public const string AuthRateLimitPolicy = "AuthPolicy";
    public const string ApiRateLimitPolicy = "ApiPolicy";

    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceTitle)
    {
        builder.AddObservability();

        var services = builder.Services;

        services.AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = context =>
                {
                    var validationErrors = context.ModelState
                        .Where(x => x.Value?.Errors.Count > 0)
                        .ToDictionary(
                            kvp => kvp.Key,
                            kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

                    return new BadRequestObjectResult(ApiResponse<object>.ErrorResponse(
                        "Validation failed",
                        ErrorCodes.VALIDATION_FAILED,
                        validationErrors));
                };
            });

        services.AddOpenApi();
        services.AddSwagger(serviceTitle);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddTransient<ForwardAuthorizationHandler>();
        services.AddTransient<ServiceTokenHandler>();

        services.AddJwtAuthentication();
        services.AddCorsFromConfiguration();
        services.AddConfiguredRateLimiting();

        // HSTS (HTTP Strict Transport Security) - Only outside development
        if (!builder.Environment.IsDevelopment())
        {
            services.AddHsts(options =>
            {
                options.Preload = true;
                options.IncludeSubDomains = true;
                options.MaxAge = TimeSpan.FromDays(365);
            });
        }

        // Antiforgery (CSRF Protection)
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "__Host-CSRF";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.HttpOnly = true;
        });

        return builder;
    }

    public static WebApplication UseServiceDefaults(this WebApplication app, string serviceTitle)
    {
        app.UseObservability();
        app.UseMiddleware<GlobalExceptionMiddleware>();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", $"{serviceTitle} v1");
            });
        }
        else
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseMiddleware<SecurityHeadersMiddleware>();

        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
        }

        app.MapControllers().RequireRateLimiting(ApiRateLimitPolicy);

        return app;
    }

    private static void AddSwagger(this IServiceCollection services, string serviceTitle)
    {
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = serviceTitle,
                Version = "v1"
            });

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Name = "Authorization",
                Description = "JWT issued by the Identity service. Example: \"Bearer {token}\""
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });
        });
    }

    private static void AddJwtAuthentication(this IServiceCollection services)
    {
        services.AddOptions<JwtSettings>()
            .BindConfiguration(JwtSettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey)),
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    NameClaimType = ClaimNames.Username,
                    RoleClaimType = ClaimNames.Role
                };

                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        var message = context.AuthenticateFailure != null
                            ? "Invalid or expired token"
                            : "Authorization header with a Bearer token is required";
                        await WriteErrorAsync(context.Response, StatusCodes.Status401Unauthorized, message, ErrorCodes.UNAUTHORIZED_ACCESS);
                    },
                    OnForbidden = context =>
                        WriteErrorAsync(context.Response, StatusCodes.Status403Forbidden,
                            "Your role is not allowed to perform this action", ErrorCodes.FORBIDDEN)
                };
            });

        // Every endpoint requires a valid token unless it is marked [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    private static void AddCorsFromConfiguration(this IServiceCollection services)
    {
        services.AddCors();
        services.AddOptions<CorsOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();

                options.AddDefaultPolicy(policy =>
                {
                    if (allowedOrigins.Contains("*"))
                    {
                        // Browsers reject credentials with a wildcard origin, so "*" means any origin without credentials.
                        policy.AllowAnyOrigin();
                    }
                    else
                    {
                        policy.WithOrigins(allowedOrigins).AllowCredentials();
                    }

                    policy.AllowAnyMethod()
                          .AllowAnyHeader()
                          .WithExposedHeaders("X-RateLimit-Remaining", "X-RateLimit-Reset");
                });
            });
    }

    private static void AddConfiguredRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<RateLimitingSettings>().BindConfiguration(RateLimitingSettings.SectionName);

        services.AddRateLimiter(options =>
        {
            // Global rate limit policy
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var settings = GetSettings(context);
                if (!settings.Enabled)
                {
                    return RateLimitPartition.GetNoLimiter("disabled");
                }

                // Get client identifier (IP address or user name)
                var clientId = context.Connection.RemoteIpAddress?.ToString()
                    ?? context.User?.Identity?.Name
                    ?? "anonymous";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientId,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = settings.GlobalPermitLimit,
                        Window = TimeSpan.FromMinutes(1)
                    });
            });

            // Policy for authentication endpoints (stricter)
            options.AddPolicy(AuthRateLimitPolicy, context =>
            {
                var settings = GetSettings(context);
                if (!settings.Enabled)
                {
                    return RateLimitPartition.GetNoLimiter("disabled");
                }

                var clientId = context.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientId,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = settings.AuthPermitLimit,
                        Window = TimeSpan.FromMinutes(settings.AuthWindowMinutes)
                    });
            });

            // Policy for API endpoints
            options.AddPolicy(ApiRateLimitPolicy, context =>
            {
                var settings = GetSettings(context);
                if (!settings.Enabled)
                {
                    return RateLimitPartition.GetNoLimiter("disabled");
                }

                var clientId = context.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: clientId,
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = settings.ApiPermitLimit,
                        Window = TimeSpan.FromMinutes(1)
                    });
            });

            options.OnRejected = (context, _) => new ValueTask(WriteErrorAsync(
                context.HttpContext.Response,
                StatusCodes.Status429TooManyRequests,
                "Rate limit exceeded. Please try again later.",
                ErrorCodes.RATE_LIMIT_EXCEEDED));
        });
    }

    private static RateLimitingSettings GetSettings(HttpContext context)
    {
        return context.RequestServices.GetRequiredService<IOptions<RateLimitingSettings>>().Value;
    }

    private static async Task WriteErrorAsync(HttpResponse response, int statusCode, string message, string errorCode)
    {
        response.StatusCode = statusCode;
        response.ContentType = "application/json";
        var json = JsonSerializer.Serialize(ApiResponse<object>.ErrorResponse(message, errorCode), JsonOptions);
        await response.WriteAsync(json, Encoding.UTF8);
    }
}
