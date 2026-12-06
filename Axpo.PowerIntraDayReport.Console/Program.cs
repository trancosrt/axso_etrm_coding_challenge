using Axpo.PowerIntraDayReport.Worker.Extensions;

var builder = Host.CreateApplicationBuilder(args);

var assembly = typeof(Program).Assembly;
var resourceName = $"{assembly.GetName().Name}.appsettings.json";
using var embeddedSettings = assembly.GetManifestResourceStream(resourceName);
if (embeddedSettings is null)
{
    throw new InvalidOperationException($"Embedded configuration resource '{resourceName}' was not found.");
}

var embeddedSettingsBuffer = new MemoryStream();
embeddedSettings.CopyTo(embeddedSettingsBuffer);
embeddedSettingsBuffer.Position = 0;

builder.Configuration.AddJsonStream(embeddedSettingsBuffer);

var externalSettingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
builder.Configuration.AddJsonFile(externalSettingsPath, optional: true, reloadOnChange: true);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "AxpoPowerIntraDayReport";
});

builder.Services.AddWorker(builder.Configuration);

using var host = builder.Build();

try
{
    await host.RunAsync();
}
catch (Exception ex)
{
    var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Application");
    logger.LogCritical(ex, "The report application stopped unexpectedly.");
    throw;
}
