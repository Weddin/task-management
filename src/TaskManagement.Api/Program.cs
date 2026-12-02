using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using OpenTelemetry.Trace;
using Serilog;
using TaskManagement.Api.Endpoints;
using TaskManagement.Api.Middleware;
using TaskManagement.Core.Validation;
using TaskManagement.Core.Services;
using TaskManagement.Eventing.Configuration;
using TaskManagement.Infrastructure;
using TaskManagement.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Logging: structured console and file output (Serilog).
// ---------------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/task-api-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

builder.Host.UseSerilog();

// ---------------------------------------------------------------------------
// Observability: OpenTelemetry traces exported to an OTLP collector.
// ---------------------------------------------------------------------------
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter(options =>
        {
            var endpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
            if (!string.IsNullOrWhiteSpace(endpoint))
            {
                options.Endpoint = new Uri(endpoint);
            }
        }));

// ---------------------------------------------------------------------------
// Composition root: persistence, eventing, application services.
// ---------------------------------------------------------------------------
builder.Services.AddTaskPersistence(builder.Configuration);
builder.Services.AddHostedService<DatabaseInitializer>();
// The API only produces task events; consuming them is the listener service's job.
builder.Services.AddTaskEventing(builder.Configuration, consumeTaskEvents: false);

// Both transports the specification asks for: the synchronous notification of the listener service and
// the event queue. TaskEvents:Transport decides which of them run.
builder.Services.AddTaskEventPublishing(builder.Configuration);

builder.Services.AddScoped<ITaskService, TaskService>();

builder.Services.AddValidatorsFromAssemblyContaining<CreateTaskRequestValidator>();

builder.Services.AddProblemDetails();
// Minimal APIs resolve their own JSON options from the shared MVC JsonOptions, so the enum
// converter is registered on both to make it apply to request binding and responses alike.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Task statuses travel as readable names ("inProgress") instead of raw integers.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddSingleton<TaskProblemDetailsHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "TaskManagement.Api.xml");
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

var app = builder.Build();

// ---------------------------------------------------------------------------
// Pipeline: error handling, Swagger, endpoints.
// ---------------------------------------------------------------------------
app.UseSerilogRequestLogging();

// Application and infrastructure exceptions become RFC 7231 problem responses here.
app.Use(async (context, next) =>
{
    var handler = context.RequestServices.GetRequiredService<TaskProblemDetailsHandler>();

    try
    {
        await next();
    }
    catch (Exception exception)
    {
        if (!handler.TryGetProblem(exception, out var statusCode, out var title, out var detail))
        {
            app.Logger.LogError(exception, "Unhandled error while processing {Path}.", context.Request.Path);
        }

        context.Response.Clear();
        await Results.Problem(title: title, detail: detail, statusCode: statusCode).ExecuteAsync(context);
    }
});

app.UseStatusCodePages();

if (app.Configuration["OpenApi:EnableSwagger"] != "false")
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGroup("/api/tasks")
    .MapTaskEndpoints()
    .WithTags("Tasks");

app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
    .WithName("Health")
    .WithSummary("Liveness probe.");

app.Run();

/// <summary>
/// Entry point of the task management API.
/// </summary>
public partial class Program;
