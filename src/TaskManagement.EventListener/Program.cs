using OpenTelemetry.Trace;
using Serilog;
using TaskManagement.Eventing.Configuration;
using TaskManagement.Eventing.Contracts;
using TaskManagement.Eventing.Ingress;

// ---------------------------------------------------------------------------
// The listener is a service of its own: it accepts task change events over HTTP (the synchronous
// interaction between services) and consumes them from the event queue (the asynchronous interaction),
// and it records whatever it receives.
// ---------------------------------------------------------------------------
var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Logging: the listener is the observability endpoint of the eventing design,
// so every task change it receives is written to the console and to a file.
// ---------------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/task-event-listener-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

builder.Services.AddSerilog();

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

// "MassTransit" consumes the MassTransit shaped events, "Raw" consumes plain JSON messages.
// In raw mode the MassTransit bus must NOT consume the event queue as well, otherwise the
// two consumers compete and each event is delivered to only one of them.
var rawMode = string.Equals(builder.Configuration["Listener:Mode"], "Raw", StringComparison.OrdinalIgnoreCase);

builder.Services.AddTaskEventing(builder.Configuration, consumeTaskEvents: !rawMode);

if (rawMode)
{
    builder.Services.AddHostedService(serviceProvider => new RawEventListenerWorker(
        serviceProvider.GetRequiredService<RabbitMqOptions>(),
        serviceProvider.GetRequiredService<EventTopology>(),
        serviceProvider.GetRequiredService<ILogger<RawEventListenerWorker>>()));
}
else
{
    builder.Services.AddHostedService<EventListenerWorker>();
}

// The synchronous method accepts one task event per call, and the log line it writes is the only result of
// that call. A request body much larger than a task event is not worth buffering here: this endpoint exists
// for the task management API, and an oversized body is a client mistake rather than a payload to store.
const long MaxTaskEventRequestBodyBytes = 16 * 1024;

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxTaskEventRequestBodyBytes);

builder.Services.AddSingleton<TaskEventIngress>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "TaskManagement.EventListener.xml");
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Configuration["OpenApi:EnableSwagger"] != "false")
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// The synchronous method of the listener: the task management API hands it the event it has just
// produced, and the event is recorded here and now. A task event is a record of something that already
// happened, so the response only says whether the record was accepted.
app.MapPost("/api/task-events", (TaskEventIngress ingress, TaskChangedEventPayload payload) =>
        ingress.TryAccept(payload, out var problem)
            ? Results.Accepted()
            : Results.Problem(
                title: "Task event is not valid",
                detail: problem,
                statusCode: StatusCodes.Status400BadRequest))
    .WithName("AcceptTaskEvent")
    .WithSummary("Receives one task change event and records it in the listener log.")
    .WithDescription("Internal method of the synchronous event channel: the task management API posts the event "
        + "it has just produced. It is not protected by authentication, like the rest of this service, so its "
        + "port is meant for the network of the service, not for the open internet.")
    .WithTags("Task events")
    .Produces(StatusCodes.Status202Accepted)
    .ProducesProblem(StatusCodes.Status400BadRequest);

app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
    .WithName("Health")
    .WithSummary("Liveness probe.")
    .WithTags("Health");

app.Run();

/// <summary>
/// Entry point of the standalone task event listener.
/// </summary>
public partial class Program;
