using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DotNetEnv;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using NoctuneAuthApi.Dtos;
using NoctuneAuthApi.Helpers;
using NoctuneAuthApi.Models;
using NoctuneAuthApi.Services;

Env.Load();

var builder = WebApplication.CreateBuilder(args);

var mongoUri = Environment.GetEnvironmentVariable("MONGO_URI");
var mongoDb = Environment.GetEnvironmentVariable("MONGO_DB");

builder.Services.AddSingleton(new MongoUserService(mongoUri!, mongoDb));
builder.Services.AddSingleton(new MongoPlaylistService(mongoUri!, mongoDb));
builder.Services.AddSingleton<IEmailService, EmailService>();

// Get JWT key from environment or configuration
var jwtKey = Environment.GetEnvironmentVariable("JWT_KEY") ?? builder.Configuration["JWT_KEY"] ?? "fallback-key-change-this-to-something-secure";
var keyBytes = Encoding.UTF8.GetBytes(jwtKey);

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Sub  // Map "sub" claim to Name
        };

        // Add event handlers for debugging
        options.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = context =>
            {
                Console.WriteLine($"Authentication failed: {context.Exception.Message}");
                return Task.CompletedTask;
            },
            OnTokenValidated = context =>
            {
                Console.WriteLine("Token validated successfully");
                // Log all claims for debugging
                foreach (var claim in context.Principal.Claims)
                {
                    Console.WriteLine($"Claim: {claim.Type} = {claim.Value}");
                }
                return Task.CompletedTask;
            },
            OnMessageReceived = context =>
            {
                var token = context.Token;
                if (!string.IsNullOrEmpty(token))
                {
                    Console.WriteLine($"Token received: {token.Substring(0, Math.Min(20, token.Length))}...");
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// ADD CORS HERE - BEFORE builder.Build()
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Noctune API",
        Version = "v1"
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Enter JWT like: Bearer {your_token}",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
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
            new string[]{}
        }
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

// USE CORS BEFORE Authentication
app.UseCors("AllowAll");

app.UseAuthentication();
app.UseAuthorization();

// Helper method to extract user ID from token
string? GetUserId(HttpContext context)
{
    var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
        ?? context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
        ?? context.User.FindFirst("sub")?.Value
        ?? context.User.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier")?.Value;
    
    Console.WriteLine($"Extracted User ID: {userId}");
    return userId;
}

// ====================
// PLAYLISTS ENDPOINTS
// ====================

// GET ALL USER'S PLAYLISTS
app.MapGet("/playlists", async (HttpContext context, MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine("GET /playlists called");
        
        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId))
        {
            Console.WriteLine("No user ID found - Unauthorized");
            return Results.Unauthorized();
        }

        var userPlaylists = await playlists.GetByUserIdAsync(userId);
        Console.WriteLine($"Found {userPlaylists.Count} playlists for user {userId}");
        
        var response = userPlaylists.Select(p => new
        {
            p.Id,
            p.Name,
            p.Description,
            TrackCount = p.TrackPaths.Count,
            p.CreatedAt,
            p.IsFavorite
        }).ToList();

        return Results.Ok(response);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error getting playlists: {ex.Message}");
        Console.WriteLine($"Stack trace: {ex.StackTrace}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// GET PLAYLIST BY ID
app.MapGet("/playlists/{id}", async (string id, HttpContext context, MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine($"GET /playlists/{id} called");
        
        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId))
        {
            Console.WriteLine("No user ID found - Unauthorized");
            return Results.Unauthorized();
        }

        var playlist = await playlists.GetByIdAsync(id);
        if (playlist == null)
        {
            Console.WriteLine($"Playlist {id} not found");
            return Results.NotFound();
        }
        
        if (playlist.UserId != userId)
        {
            Console.WriteLine($"User {userId} not authorized for playlist {id} (owned by {playlist.UserId})");
            return Results.Forbid();
        }

        return Results.Ok(new
        {
            playlist.Id,
            playlist.Name,
            playlist.Description,
            playlist.TrackPaths,
            TrackCount = playlist.TrackPaths.Count,
            playlist.CreatedAt,
            playlist.IsFavorite
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error getting playlist: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// CREATE PLAYLIST
app.MapPost("/playlists", async (
    CreatePlaylistRequest request,
    HttpContext context,
    MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine("POST /playlists called");
        Console.WriteLine($"Request: Name={request.Name}, Description={request.Description}");
        
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            Console.WriteLine("Playlist name is empty");
            return Results.BadRequest("Playlist name is required.");
        }

        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId))
        {
            Console.WriteLine("No user ID found - Unauthorized");
            return Results.Unauthorized();
        }

        var playlist = new Playlist
        {
            UserId = userId,
            Name = request.Name,
            Description = request.Description
        };

        Console.WriteLine($"Creating playlist for user {userId}...");
        var id = await playlists.CreateAsync(playlist);
        Console.WriteLine($"Playlist created with ID: {id}");
        
        return Results.Created($"/playlists/{id}", new { Id = id, Name = playlist.Name });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error creating playlist: {ex.Message}");
        Console.WriteLine($"Stack trace: {ex.StackTrace}");
        return Results.Problem($"Error creating playlist: {ex.Message}");
    }
}).RequireAuthorization();

// UPDATE PLAYLIST
app.MapPut("/playlists/{id}", async (
    string id,
    UpdatePlaylistRequest request,
    HttpContext context,
    MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine($"PUT /playlists/{id} called");
        
        var playlist = await playlists.GetByIdAsync(id);
        if (playlist == null)
        {
            Console.WriteLine($"Playlist {id} not found");
            return Results.NotFound();
        }

        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId) || userId != playlist.UserId)
        {
            Console.WriteLine("Unauthorized to update playlist");
            return Results.Forbid();
        }

        playlist.Name = request.Name;
        playlist.Description = request.Description;
        await playlists.UpdateAsync(playlist);
        
        Console.WriteLine($"Playlist {id} updated successfully");
        return Results.Ok("Playlist updated.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error updating playlist: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// DELETE PLAYLIST
app.MapDelete("/playlists/{id}", async (
    string id,
    HttpContext context,
    MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine($"DELETE /playlists/{id} called");
        
        var playlist = await playlists.GetByIdAsync(id);
        if (playlist == null)
        {
            Console.WriteLine($"Playlist {id} not found");
            return Results.NotFound();
        }

        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId) || userId != playlist.UserId)
        {
            Console.WriteLine("Unauthorized to delete playlist");
            return Results.Forbid();
        }

        await playlists.DeleteAsync(id);
        Console.WriteLine($"Playlist {id} deleted successfully");
        
        return Results.Ok("Playlist deleted.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error deleting playlist: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// ADD TRACK TO PLAYLIST
app.MapPost("/playlists/{id}/tracks", async (
    string id,
    [FromBody] AddToPlaylistRequest request,
    HttpContext context,
    MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine($"POST /playlists/{id}/tracks called");
        Console.WriteLine($"Track path: {request.TrackPath}");
        
        var playlist = await playlists.GetByIdAsync(id);
        if (playlist == null)
        {
            Console.WriteLine($"Playlist {id} not found");
            return Results.NotFound();
        }

        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId) || userId != playlist.UserId)
        {
            Console.WriteLine("Unauthorized to add track");
            return Results.Forbid();
        }

        await playlists.AddTrackAsync(id, request.TrackPath);
        Console.WriteLine("Track added successfully");
        
        return Results.Ok("Track added to playlist.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error adding track: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// REMOVE TRACK FROM PLAYLIST
app.MapDelete("/playlists/{id}/tracks", async (
    string id,
    [FromBody] AddToPlaylistRequest request,
    HttpContext context,
    MongoPlaylistService playlists) =>
{
    try
    {
        Console.WriteLine($"DELETE /playlists/{id}/tracks called");
        Console.WriteLine($"Track path: {request.TrackPath}");
        
        var playlist = await playlists.GetByIdAsync(id);
        if (playlist == null)
        {
            Console.WriteLine($"Playlist {id} not found");
            return Results.NotFound();
        }

        var userId = GetUserId(context);
        
        if (string.IsNullOrEmpty(userId) || userId != playlist.UserId)
        {
            Console.WriteLine("Unauthorized to remove track");
            return Results.Forbid();
        }

        await playlists.RemoveTrackAsync(id, request.TrackPath);
        Console.WriteLine("Track removed successfully");
        
        return Results.Ok("Track removed from playlist.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error removing track: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

// ====================
// AUTH ENDPOINTS
// ====================

// REGISTER
app.MapPost("/auth/register", async (
    RegisterRequest request,
    MongoUserService users,
    IEmailService emailService) =>
{
    try
    {
        Console.WriteLine($"POST /auth/register called for email: {request.Email}");
        
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            Console.WriteLine("Email or password is empty");
            return Results.BadRequest("Email and password are required.");
        }

        var existing = await users.GetByEmailAsync(request.Email);
        if (existing != null)
        {
            Console.WriteLine("Email already registered");
            return Results.BadRequest("Email already registered.");
        }

        var verifyCode = new Random().Next(100000, 999999).ToString();
        var hash = BCrypt.Net.BCrypt.HashPassword(request.Password);

        var user = new User
        {
            Email = request.Email,
            PasswordHash = hash,
            IsVerified = false,
            VerificationCode = verifyCode
        };

        await users.CreateAsync(user);
        Console.WriteLine($"User created with verification code: {verifyCode}");

        var html = $@"<p>Welcome to <b>Noctune</b>!</p>
               <p>Your verification code is:</p>
               <h2 style='color: #4CAF50; letter-spacing: 5px;'>{verifyCode}</h2>
               <p>Enter this code to verify your account.</p>
               <p><em>This code will expire soon.</em></p>";

        await emailService.SendAsync(
            request.Email,
            "Verify your Noctune Account",
            html
        );

        return Results.Ok("Verification code sent to your email.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error in register: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
});

// VERIFY
app.MapPost("/auth/verify", async (VerifyRequest request, MongoUserService users) =>
{
    try
    {
        Console.WriteLine($"POST /auth/verify called with code: {request.Code}");
        
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            Console.WriteLine("Verification code is empty");
            return Results.BadRequest("Verification code is required.");
        }

        var user = await users.GetByVerificationCodeAsync(request.Code);
        if (user == null)
        {
            Console.WriteLine("Invalid verification code");
            return Results.BadRequest("Invalid or expired verification code.");
        }

        user.IsVerified = true;
        user.VerificationCode = null;
        await users.UpdateAsync(user);
        
        Console.WriteLine($"User {user.Email} verified successfully");
        return Results.Ok("Email verified! You may now log in.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error in verify: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
});

// LOGIN
app.MapPost("/auth/login", async (LoginRequest request, MongoUserService users, IConfiguration config) =>
{
    try
    {
        Console.WriteLine($"POST /auth/login called for email: {request.Email}");
        
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            Console.WriteLine("Email or password is empty");
            return Results.BadRequest("Email and password are required.");
        }

        var user = await users.GetByEmailAsync(request.Email);
        if (user == null)
        {
            Console.WriteLine("User not found");
            return Results.BadRequest("Invalid credentials.");
        }

        var valid = BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash);
        if (!valid)
        {
            Console.WriteLine("Invalid password");
            return Results.BadRequest("Invalid credentials.");
        }

        if (user.IsVerified == false)
        {
            Console.WriteLine("Email not verified");
            return Results.BadRequest("Email not verified. Check your inbox.");
        }

        var jwtKeyLocal = Environment.GetEnvironmentVariable("JWT_KEY") ?? config["JWT_KEY"];
        if (string.IsNullOrEmpty(jwtKeyLocal))
        {
            Console.WriteLine("JWT key not configured");
            return Results.StatusCode(500);
        }

        var token = JwtTokenHelper.Generate(user, jwtKeyLocal);
        Console.WriteLine($"Token generated for user {user.Email} (ID: {user.Id})");
        Console.WriteLine($"Token: {token}");
        
        var response = new LoginResponse { Token = token, Email = user.Email };

        return Results.Ok(response);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error in login: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
});


app.MapGet("/auth/me", (HttpContext ctx) =>
{
    try
    {
        Console.WriteLine("GET /auth/me called");
        
        var userId = GetUserId(ctx);
        var email = ctx.User.FindFirst(JwtRegisteredClaimNames.Email)?.Value
                    ?? ctx.User.FindFirst("email")?.Value;
        
        Console.WriteLine($"User ID: {userId}, Email: {email}");
        
        return Results.Ok(new { sub = userId, email });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error in /auth/me: {ex.Message}");
        return Results.Problem($"Error: {ex.Message}");
    }
}).RequireAuthorization();

Console.WriteLine("=================================");
Console.WriteLine("Starting Noctune API...");
Console.WriteLine($"MongoDB URI: {mongoUri}");
Console.WriteLine($"MongoDB Database: {mongoDb}");
Console.WriteLine($"JWT Key configured: {!string.IsNullOrEmpty(jwtKey)}");
Console.WriteLine("=================================");

app.Run();