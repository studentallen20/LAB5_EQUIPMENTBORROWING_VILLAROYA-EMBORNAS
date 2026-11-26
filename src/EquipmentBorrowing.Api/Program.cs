using System.Text.Json;
using EquipmentBorrowing.Api.Dtos;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Infrastructure.Persistence;
using EquipmentBorrowing.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// --- Database ---
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<EquipmentBorrowingDbContext>(options =>
    options.UseNpgsql(connectionString));

// --- Repositories & UoW ---
builder.Services.AddScoped<IStudentRepository, EfStudentRepository>();
builder.Services.AddScoped<IEquipmentRepository, EfEquipmentRepository>();
builder.Services.AddScoped<IBorrowingRepository, EfBorrowingRepository>();
builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();

// --- Application Services ---
builder.Services.AddScoped<RegisterStudentService>();
builder.Services.AddScoped<UpdateStudentService>();
builder.Services.AddScoped<ChangeStudentEligibilityService>();
builder.Services.AddScoped<RegisterEquipmentService>();
builder.Services.AddScoped<UpdateEquipmentService>();
builder.Services.AddScoped<GetAllEquipmentService>();
builder.Services.AddScoped<GetAvailableEquipmentService>();
builder.Services.AddScoped<BorrowEquipmentService>();
builder.Services.AddScoped<CheckOutMultipleEquipmentService>();
builder.Services.AddScoped<ReturnEquipmentService>();
builder.Services.AddScoped<GetActiveBorrowingsService>();
builder.Services.AddScoped<GetStudentBorrowingHistoryService>();
builder.Services.AddScoped<GetEquipmentBorrowingHistoryService>();
builder.Services.AddScoped<SearchBorrowingsService>();

// --- OpenAPI ---
builder.Services.AddOpenApi();

// --- Controllers & Uniform 400 Validation Error Body ---
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var firstError = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
                ?? "Invalid request syntax or field values.";

            return new BadRequestObjectResult(new ErrorResponse("VALIDATION_ERROR", firstError));
        };
    });

// --- CORS (allow Avalonia desktop) ---
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

var app = builder.Build();

// --- Global Error Handling Middleware (BR-18, BR-19) ---
app.UseMiddleware<EquipmentBorrowing.Api.Middleware.GlobalExceptionMiddleware>();

// --- Uniform 404 / 405 JSON Error Bodies for unmatched routes or wrong HTTP methods ---
app.UseStatusCodePages(async statusCodeContext =>
{
    var response = statusCodeContext.HttpContext.Response;
    if (response.HasStarted) return;

    if (response.StatusCode == StatusCodes.Status404NotFound &&
        string.IsNullOrEmpty(response.ContentType))
    {
        response.ContentType = "application/json";
        await response.WriteAsJsonAsync(new ErrorResponse("NOT_FOUND", "The requested endpoint or resource was not found."));
    }
    else if (response.StatusCode == StatusCodes.Status405MethodNotAllowed &&
             string.IsNullOrEmpty(response.ContentType))
    {
        response.ContentType = "application/json";
        await response.WriteAsJsonAsync(new ErrorResponse("METHOD_NOT_ALLOWED", "The HTTP method is not allowed for this endpoint."));
    }
});

app.UseCors();
app.MapOpenApi();
app.MapControllers();

// --- Initialize Database on Startup (graceful if DB is temporarily unreachable for T08 testing) ---
try
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
}
catch (Exception ex)
{
    app.Logger.LogWarning("Database initialization skipped or failed on startup: {Message}", ex.Message);
}

app.Run();

// Make the implicit Program class accessible to integration tests
public partial class Program { }
