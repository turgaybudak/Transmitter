using JobScheduler.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// Configuration
var basePath = AppContext.BaseDirectory;
builder.Configuration
    .SetBasePath(basePath)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddEnvironmentVariables();

// JobScheduler servislerini ekle
builder.Services.AddJobSchedulerServices(builder.Configuration);

// Loglama
builder.Services.AddLogging(logging =>
{
    logging.ClearProviders();
    logging.AddConsole();
    logging.AddDebug();
    logging.SetMinimumLevel(LogLevel.Information);
});

var host = builder.Build();

Console.WriteLine("===========================================");
Console.WriteLine("  Transmitter Job Scheduler Başlatılıyor  ");
Console.WriteLine("===========================================");
Console.WriteLine();

try
{
    await host.RunAsync();
}
catch (Exception ex)
{
    Console.WriteLine($"Uygulama hatası: {ex.Message}");
    Console.WriteLine($"Stack trace: {ex.StackTrace}");
    throw;
}